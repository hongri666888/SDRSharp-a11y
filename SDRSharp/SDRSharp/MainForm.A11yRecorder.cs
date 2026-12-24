using SDRSharp.Radio;
using System;
using System.Globalization;
using System.IO;
using System.Threading;

namespace SDRSharp
{
	public partial class MainForm
	{
		// A11yAudioRecorder 是独立类不是嵌套类，只能看到 internal 以上的成员，
		// 所以下面两个采样率常量必须是 internal，private 会报 CS0122。
		// 录音默认值。这些都可以在 SDRSharp.exe.Config 里改，不用重新编译。
		private const int RecorderMaxMinutesDefault = 60;
		private const int RecorderMinFreeMegabytes = 500;
		private const int RecorderDiskCheckMs = 60000;
		internal const double RecorderSampleRateFallback = 48000.0;
		// 文件固定写 44.1 千赫：回放端不必重采样，任何声卡都能直接播。
		internal const double RecorderOutputSampleRate = 44100.0;
		// 每分钟约 5.5 兆（48 千赫、单声道、16 位），掉到 100 兆就停，
		// 留出写头和改名的余量，也不至于把系统盘塞满。
		private const int RecorderStopFreeMegabytes = 100;

		private A11yAudioRecorder _audioRecorder;
		private System.Windows.Forms.Timer _recorderTimer;
		private int _recorderLastDiskCheckTick;
		private string _recorderLastFolder;

		/// <summary>
		/// 只建定时器，不建录音对象。录音对象在第一次按 Ctrl+R 时才创建：
		/// 不录音的人不该为此多背一个后台线程和几兆缓冲。
		/// </summary>
		private void InstallAudioRecorder()
		{
			if (this._recorderTimer != null)
			{
				return;
			}
			this._recorderTimer = new System.Windows.Forms.Timer();
			this._recorderTimer.Interval = 1000;
			this._recorderTimer.Tick += this.RecorderTimerTick;
		}

		/// <summary>
		/// Ctrl+R：开始或停止录音。开始前拦三种不该录的情况——没在接收、
		/// 磁盘不够、目录写不进；每种都给出下一步该按什么，而不是只说"失败"。
		/// </summary>
		private void ToggleRecordingForKeyboard()
		{
			if (this._audioRecorder != null)
			{
				// 守听自动开的录音：用户按 Ctrl 加 R 一律视为接管，这一段继续录、改成手动，
				// 守听退回只看。停掉他按下的这次录音，等于把"我要自己管"读成"别录了"。
				if (this._watchRecordByWatch)
				{
					this._watchRecordByWatch = false;
					this._watchMode = 1;
					this._accessibilityAnnouncer.Announce("这段录音继续录，守听退回只看", false);
					return;
				}
				this.StopRecordingAndAnnounce(null);
				return;
			}
			this.StartRecordingForKeyboard();
		}

		private void StartRecordingForKeyboard()
		{
			this.StartRecordingCore(false);
		}

		/// <summary>
		/// 录音的实际入口。fromWatch 为真表示这次是守听警戒自己开的：
		/// 播报要说明"信号消失会自动停止"，并且把这次录音登记给守听，
		/// 好让关闭守听、手动接管、外部停录三种情况都能认出它。
		/// </summary>
		private void StartRecordingCore(bool fromWatch)
		{
			if (this.IsAudioIdle())
			{
				this._accessibilityAnnouncer.Announce("请先开始接收再录音，按 Ctrl 加 Shift 加空格 开始接收", false);
				return;
			}
			double sampleRate = this.AudioSampleRate;
			if (sampleRate < 1000.0)
			{
				sampleRate = RecorderSampleRateFallback;
			}
			int maxMinutes = Utils.GetIntSetting("A11y.RecordingMaxMinutes", RecorderMaxMinutesDefault);
			if (maxMinutes < 1)
			{
				maxMinutes = 1;
			}
			if (maxMinutes > 600)
			{
				maxMinutes = 600;
			}
			// WAV 的两个长度字段都是 32 位有符号：数据超过 2G 就放不下，回放端会读成
			// 0 时长，或者干脆判坏。文件固定 44.1 千赫、单声道、16 位，每秒 88200 字节，
			// 2^31 字节只够 405 分钟——与配置的上限取小，不自动分段：分段会让盲人在不知情
			// 的情况下多出几个文件，录音列表、时长、播放切换全要跟着改。
			int maxBytesMinutes = (int)(((long)int.MaxValue - 1024L) / (2L * (long)RecorderOutputSampleRate) / 60L);
			bool maxClamped = false;
			if (maxMinutes > maxBytesMinutes)
			{
				maxMinutes = maxBytesMinutes;
				maxClamped = true;
			}
			// 被钳了才提一句：正常配置下这句话没有任何信息量。
			string maxNote = maxClamped ? "。配置的时长超过文件上限，最长录 " + maxMinutes + " 分钟" : string.Empty;
			string folder = this.ResolveRecordingFolder();
			long freeMegabytes = MainForm.GetFreeMegabytes(folder);
			if (freeMegabytes >= 0 && freeMegabytes < RecorderMinFreeMegabytes)
			{
				this._accessibilityAnnouncer.Announce("磁盘剩余空间不足 " + RecorderMinFreeMegabytes + " 兆，无法开始录音，请先清理磁盘", false);
				return;
			}
			long frequency = this.Frequency;
			// A11y 分文件一律写完整限定名，不依赖 using：MainForm 里存在同名属性，
			// 少了 using 时会绑到属性上，报 CS0118 / CS0176。
			SDRSharp.Radio.DetectorType detector = this._vfo.DetectorType;
			string fileName = "SDR-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
				+ "-" + MainForm.FormatRecordingFrequency(frequency)
				+ "-" + detector.ToString() + ".wav";
			string path = Path.Combine(folder, fileName);
			A11yAudioRecorder recorder = null;
			try
			{
				Directory.CreateDirectory(folder);
				recorder = new A11yAudioRecorder(sampleRate, path, maxMinutes * 60);
			}
			catch (Exception ex)
			{
				// 配置项把录音目录指到了别处、而那里写不进去时，兜回程序目录的录音文件夹。
				// 不再退到"我的音乐"：同一台机器上分成两处，换台电脑就找不全了。
				if (recorder == null)
				{
					string fallback = this.ResolveRecordingFallbackFolder();
					if (!string.Equals(fallback, folder, StringComparison.OrdinalIgnoreCase))
					{
						try
						{
							Directory.CreateDirectory(fallback);
							path = Path.Combine(fallback, fileName);
							folder = fallback;
							recorder = new A11yAudioRecorder(sampleRate, path, maxMinutes * 60);
						}
						catch (Exception ex2)
						{
							this.RecorderDiag("REC fail path=" + path + " ex=" + ex2.GetType().Name + " msg=" + ex2.Message);
						}
					}
					if (recorder == null)
					{
						this.RecorderDiag("REC fail path=" + path + " ex=" + ex.GetType().Name + " msg=" + ex.Message);
						this._accessibilityAnnouncer.Announce("录音启动失败，写不进录音目录", false);
						return;
					}
				}
			}
			recorder.OutputGain = this.ResolveOutputGain();
			this._hookManager.RegisterStreamHook(recorder, ProcessorType.FilteredAudioOutput);
			this._audioRecorder = recorder;
			this._watchRecordByWatch = fromWatch;
			this._recorderLastFolder = folder;
			this._recorderLastDiskCheckTick = Environment.TickCount;
			if (this._recorderTimer != null)
			{
				this._recorderTimer.Start();
			}
			this.RecorderDiag("REC start path=" + path + " rateIn=" + sampleRate.ToString("0", CultureInfo.InvariantCulture)
				+ " rateOut=" + RecorderOutputSampleRate.ToString("0", CultureInfo.InvariantCulture)
				+ " max=" + maxMinutes + "min mode=" + detector.ToString());
			string mode = this.DescribeDemodulator();
			if (string.IsNullOrEmpty(mode))
			{
				mode = detector.ToString();
			}
			if (fromWatch)
			{
				this._accessibilityAnnouncer.Announce("守听开始录音，" + this._accessibilityAnnouncer.FormatFrequency(frequency) + "，" + mode + "。信号消失会自动停止" + maxNote, false);
				return;
			}
			this._accessibilityAnnouncer.Announce("开始录音，" + this._accessibilityAnnouncer.FormatFrequency(frequency) + "，" + mode + this.OnceHint("record-stop-key", "。再按 Ctrl 加 R 停止") + maxNote, false);
		}

		/// <summary>
		/// 停止录音。reason 为空表示用户自己按的；不为空表示自动停，先把原因念出来。
		/// 时长、文件是否落盘，都以写线程实际写进去的样本数为准，不看墙上时间。
		/// </summary>
		private void StopRecordingAndAnnounce(string reason)
		{
			A11yAudioRecorder recorder = this._audioRecorder;
			if (recorder == null)
			{
				return;
			}
			this._audioRecorder = null;
			if (this._recorderTimer != null)
			{
				this._recorderTimer.Stop();
			}
			this._hookManager.UnregisterStreamHook(recorder);
			double seconds = 0.0;
			string savedPath = null;
			try
			{
				seconds = recorder.StopAndClose();
				savedPath = recorder.SavedPath;
			}
			catch (Exception ex)
			{
				this.RecorderDiag("REC stop fail ex=" + ex.GetType().Name + " msg=" + ex.Message);
			}
			finally
			{
				recorder.Dispose();
			}
			this.RecorderDiag("REC stop seconds=" + seconds.ToString("0.0", CultureInfo.InvariantCulture)
				+ " saved=" + (savedPath == null ? "0" : "1") + " reason=" + (reason == null ? "manual" : reason)
				+ " peak=" + recorder.PeakSample.ToString(CultureInfo.InvariantCulture)
				+ " gain=" + recorder.OutputGain.ToString("0.###", CultureInfo.InvariantCulture));
			string duration = MainForm.FormatRecordingDuration(seconds);
			if (string.IsNullOrEmpty(savedPath))
			{
				this._accessibilityAnnouncer.Announce((reason == null ? string.Empty : reason + "，") + "录音没有录到内容，没有生成文件", false);
				return;
			}
			// 念实际落盘的那个目录，不念"程序目录"这种想当然的说法：
			// 配置项把录音目录指到别处、那里又写不进去时会退回程序目录，念错地方一样是骗人。
			string folder = null;
			try
			{
				folder = Path.GetDirectoryName(savedPath);
			}
			catch (Exception)
			{
				folder = null;
			}
			string where = this.OnceHint("recording-path", string.IsNullOrEmpty(folder) ? string.Empty : "，文件在 " + folder + " 里，按 Shift 加 R 打开");
			this._accessibilityAnnouncer.Announce(
				(reason == null ? string.Empty : reason + "，") + "录音已停止，时长 " + duration + "，文件已保存" + where, false);
		}

		/// <summary>每秒一次的守护。四个自动停条件都在这里判，判到就停并说清原因。</summary>
		private void RecorderTimerTick(object sender, EventArgs e)
		{
			A11yAudioRecorder recorder = this._audioRecorder;
			if (recorder == null)
			{
				if (this._recorderTimer != null)
				{
					this._recorderTimer.Stop();
				}
				return;
			}
			if (this.IsAudioIdle())
			{
				this.StopRecordingAndAnnounce("接收已停止");
				return;
			}
			double liveRate = this.AudioSampleRate;
			// 和输入采样率比，不能和文件写入率 44100 比：后者是固定的，比了必然不等。
			if (liveRate > 1000.0 && Math.Abs(liveRate - recorder.InputSampleRateValue) > 1.0)
			{
				// 换带宽或换模式会把采样率改掉，而重采样比例在开录时就定死了，
				// 中途改率必然跑调。停下来重录一遍，比录出一条变调的文件强。
				this.StopRecordingAndAnnounce("采样率已变化");
				return;
			}
			if (recorder.ElapsedSeconds >= recorder.MaxSeconds)
			{
				this.StopRecordingAndAnnounce("已达到录音时长上限");
				return;
			}
			int now = Environment.TickCount;
			if (unchecked(now - this._recorderLastDiskCheckTick) >= RecorderDiskCheckMs)
			{
				this._recorderLastDiskCheckTick = now;
				long freeMegabytes = MainForm.GetFreeMegabytes(this._recorderLastFolder);
				if (freeMegabytes >= 0 && freeMegabytes < RecorderStopFreeMegabytes)
				{
					this.StopRecordingAndAnnounce("磁盘快满了");
					return;
				}
			}
			// 音量随时会变，波段记忆也会自己改它；录音电平跟着走，
			// 免得录到一半用户调了音量，同一个文件前后两段响度对不上。
			recorder.OutputGain = this.ResolveOutputGain();
			if (recorder.DroppedBlocks > 0 && !recorder.OverflowAnnounced)
			{
				recorder.OverflowAnnounced = true;
				this.RecorderDiag("REC overflow dropped=" + recorder.DroppedBlocks);
				this._accessibilityAnnouncer.AnnounceBackground("录音缓冲区溢出，刚才可能丢了一小段");
			}
		}

		/// <summary>
		/// 录音要补的那一级增益。SDR# 在把音频交给声卡之前会乘 10 的 audioGain 除以 10 次方，
		/// 这台机器上 audioGain 是 50，等于十万倍；录音点在它上游，不补这一级就等于录静音。
		/// unityGain 打开时程序自己不乘，录音也就不该乘。
		/// </summary>
		private float ResolveOutputGain()
		{
			StreamControl control = this._streamControl;
			if (control == null || !control.ScaleOutput)
			{
				return 1f;
			}
			double gain = Math.Pow(10.0, control.AudioGain / 10.0);
			if (double.IsNaN(gain) || double.IsInfinity(gain) || gain <= 0.0)
			{
				return 1f;
			}
			if (gain > 1000000.0)
			{
				gain = 1000000.0;
			}
			return (float)gain;
		}

		/// <summary>Shift+R：打开录音目录。第一次用的时候连目录一起建出来。</summary>
		private void OpenRecordingFolderForKeyboard()
		{
			// 优先开"刚才实际用的那个目录"：配置项指到别处又写不进时，录音退回了程序目录，
			// 这时还按默认路径开，打开的会是个空目录。
			string folder = string.IsNullOrEmpty(this._recorderLastFolder) ? this.ResolveRecordingFolder() : this._recorderLastFolder;
			try
			{
				Directory.CreateDirectory(folder);
				System.Diagnostics.Process.Start(folder);
			}
			catch (Exception ex)
			{
				this.RecorderDiag("REC open folder fail path=" + folder + " ex=" + ex.GetType().Name + " msg=" + ex.Message);
				this._accessibilityAnnouncer.Announce("打不开录音目录", false);
				return;
			}
			this._accessibilityAnnouncer.Announce("已打开录音目录，" + folder, false);
		}

		/// <summary>
		/// 录音落在程序目录的"录音"文件夹里：名字是中文，用资源管理器导航时直接念得出来；
		/// 位置跟着程序走，整个目录拷到别处录音也跟着走，不会因为换盘符就找不到。
		/// 配置项可以整条换掉。
		/// </summary>
		private string ResolveRecordingFolder()
		{
			string configured = Utils.GetStringSetting("A11y.RecordingFolder", string.Empty);
			if (!string.IsNullOrEmpty(configured))
			{
				return configured;
			}
			return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "录音");
		}

		/// <summary>
		/// 兜底目录也回程序目录：只有配置项把录音目录指到别处、而那里写不进去时才走到这里。
		/// 不散落到"我的音乐"，是为了让所有录音始终待在软件旁边，换台电脑拷过去就能听。
		/// </summary>
		private string ResolveRecordingFallbackFolder()
		{
			return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "录音");
		}

		private static long GetFreeMegabytes(string path)
		{
			try
			{
				string full = Path.GetFullPath(path);
				string root = Path.GetPathRoot(full);
				if (string.IsNullOrEmpty(root))
				{
					return -1L;
				}
				DriveInfo drive = new DriveInfo(root);
				if (!drive.IsReady)
				{
					return -1L;
				}
				return drive.AvailableFreeSpace / (1024L * 1024L);
			}
			catch (Exception)
			{
				return -1L;
			}
		}

		/// <summary>145.500MHz 这种写法直接进文件名：读屏念文件名时，频率一眼能认出来。</summary>
		private static string FormatRecordingFrequency(long hertz)
		{
			double mhz = hertz / 1000000.0;
			return mhz.ToString("0.000", CultureInfo.InvariantCulture) + "MHz";
		}

		/// <summary>秒数念成"2 分 10 秒"；整分钟不带"0 秒"，读屏念"零秒"很别扭。</summary>
		private static string FormatRecordingDuration(double seconds)
		{
			int total = (int)Math.Round(seconds);
			if (total < 1)
			{
				return "不到 1 秒";
			}
			if (total < 60)
			{
				return total + " 秒";
			}
			int minutes = total / 60;
			int rest = total % 60;
			if (rest == 0)
			{
				return minutes + " 分钟";
			}
			return minutes + " 分 " + rest + " 秒";
		}

		private void RecorderDiag(string text)
		{
			if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag(text);
			}
		}
	}

	/// <summary>
	/// 录音处理器：挂在 FilteredAudioOutput 钩子上，拿到的正是解调、滤波、静噪之后、
	/// 音量增益之前的那一份音频。挂在增益之前是有意的——录音期间调音量不该改变文件内容。
	///
	/// 数据布局：交织立体声，左右两路内容相同，取平均降成单声道再存 16 位。
	/// 采样率：输入随当前前端走（实测 37.5 千赫），文件一律写 44.1 千赫，
	/// 中间做一次线性重采样——44.1 是所有声卡都认的值，回放端不必再换算。
	/// 线程模型：Process 在音频线程被回调，只做"降混、重采样与写块"，绝不碰磁盘；
	/// 写盘全部交给一个后台线程，队列写满就丢块并计数，宁可丢一小段也不卡音频。
	/// </summary>
	internal sealed class A11yAudioRecorder : IRealProcessor, IDisposable
	{
		private const int BlockSamples = 8192;
		private const int BlockCount = 64;

		private readonly object _sync = new object();
		private readonly short[][] _free = new short[BlockCount][];
		private readonly short[][] _ready = new short[BlockCount][];
		private readonly byte[] _byteBuffer = new byte[BlockSamples * 2];

		private double _sampleRate;
		private double _inputRate;
		private double _resampleStep = 1.0;
		private float _resampleLast;
		private double _resamplePhase;
		private bool _resamplePrimed;
		private double _maxSeconds;
		// 输出增益（线性倍数）。SDR# 把音频交给声卡之前会乘 10 的 audioGain 除以 10 次方，
		// 这台机器上是 50 分贝，也就是十万倍；录音点在那级增益上游，
		// 不把这一级补回来，录下来的就是一条比听到的小 50 分贝的近乎静音的轨。
		private float _outputGain = 1f;
		private int _peakSample;
		private bool _enabled;
		private bool _stopRequested;
		private bool _closed;
		private short[] _pending;
		private int _pendingCount;
		private int _freeCount;
		private int _readyHead;
		private int _readyTail;
		private int _readyCount;
		private long _droppedBlocks;
		private long _framesWritten;
		private bool _writeFailed;
		private Thread _writer;
		private FileStream _stream;
		private long _dataBytes;
		private readonly string _tempPath;
		private readonly string _finalPath;

		public A11yAudioRecorder(double inputSampleRate, string finalPath, double maxSeconds)
		{
			// 文件一律按 44.1 千赫写：这是所有声卡都认的值，回放端不必再重采样。
			// 输入采样率随当前前端走（实测 37.5 千赫），两者之差在这里换算掉。
			this._inputRate = (inputSampleRate > 1000.0) ? inputSampleRate : MainForm.RecorderSampleRateFallback;
			this._sampleRate = MainForm.RecorderOutputSampleRate;
			this._resampleStep = this._inputRate / this._sampleRate;
			this._maxSeconds = (maxSeconds > 1.0) ? maxSeconds : 60.0;
			this._finalPath = finalPath;
			this._tempPath = finalPath + ".part";
			for (int i = 0; i < BlockCount - 1; i++)
			{
				this._free[i] = new short[BlockSamples];
			}
			this._freeCount = BlockCount - 1;
			this._pending = new short[BlockSamples];
			try
			{
				this._stream = new FileStream(this._tempPath, FileMode.Create, FileAccess.ReadWrite, FileShare.Read, 65536);
				this.WriteHeader();
			}
			catch (Exception)
			{
				// 构造失败就把已经建出来的 .part 收掉：调用方只会看到一次失败，
				// 不该在录音文件夹里留一串空壳文件。
				if (this._stream != null)
				{
					try
					{
						this._stream.Close();
					}
					catch (Exception)
					{
					}
					this._stream = null;
				}
				try
				{
					File.Delete(this._tempPath);
				}
				catch (Exception)
				{
				}
				throw;
			}
			this._enabled = true;
			this._writer = new Thread(this.WriterLoop);
			this._writer.IsBackground = true;
			this._writer.Name = "Audio Recorder Writer";
			this._writer.Start();
		}

		public bool Enabled
		{
			get { return this._enabled; }
			set { this._enabled = value; }
		}

		public double SampleRate
		{
			get { return this._sampleRate; }
			set { this._sampleRate = value; }
		}

		public double SampleRateValue
		{
			get { return this._sampleRate; }
		}
		
		/// <summary>重采样之前的输入采样率。停录守护拿它和实时采样率比，
		/// 判断录制途中前端有没有改率；不能拿文件写入率 44100 去比。</summary>
		public double InputSampleRateValue
		{
			get { return this._inputRate; }
		}

		/// <summary>录音电平倍数，由主窗口按当前输出增益喂进来。</summary>
		public float OutputGain
		{
			get { return this._outputGain; }
			set { this._outputGain = (value > 0f && !float.IsNaN(value) && !float.IsInfinity(value)) ? value : 1f; }
		}

		/// <summary>录到的最大样本绝对值，停止时写进日志，用来一眼看出是不是录成了静音。</summary>
		public int PeakSample
		{
			get { return this._peakSample; }
		}

		public double MaxSeconds
		{
			get { return this._maxSeconds; }
		}

		public double ElapsedSeconds
		{
			get { return (this._sampleRate > 0.0) ? (this._framesWritten / this._sampleRate) : 0.0; }
		}

		public long DroppedBlocks
		{
			get { return this._droppedBlocks; }
		}

		public bool OverflowAnnounced { get; set; }

		/// <summary>停止之后才有意义：没写进任何样本时返回 null，调用方据此不念"已保存"。</summary>
		public string SavedPath
		{
			get { return (this._dataBytes > 0 && !this._writeFailed) ? this._finalPath : null; }
		}

		public unsafe void Process(float* buffer, int length)
		{
			if (!this._enabled)
			{
				return;
			}
			// 整块持锁：锁内只有降混和写内存，微秒级；换来的好处是停止时能安全地
			// 把半块数据收尾，不会出现"Process 正写到一半、主线程把缓冲搬走"。
			lock (this._sync)
			{
				if (this._stopRequested)
				{
					return;
				}
				if (this._pending == null)
				{
					if (this._freeCount == 0)
					{
						this._droppedBlocks++;
						return;
					}
					this._pending = this._free[--this._freeCount];
					this._pendingCount = 0;
				}
				float gain = this._outputGain;
				for (int i = 0; i + 1 < length; i += 2)
				{
					float mono = (buffer[i] + buffer[i + 1]) * 0.5f * gain;
					if (!this._resamplePrimed)
					{
						this._resampleLast = mono;
						this._resamplePrimed = true;
						continue;
					}
					// 线性重采样：输出 44.1 千赫，输入 37.5 千赫时每个输入样本产出约 1.176 个
					// 输出样本。相位跨块保留，块与块之间不会出现断点。
					while (this._resamplePhase < 1.0)
					{
						float value = this._resampleLast + (mono - this._resampleLast) * (float)this._resamplePhase;
						this._pending[this._pendingCount++] = A11yAudioRecorder.ToPcm16(value);
						if (this._pendingCount >= BlockSamples)
						{
							this.PublishPending();
							if (this._pending == null)
							{
								return;
							}
						}
						this._resamplePhase += this._resampleStep;
					}
					this._resamplePhase -= 1.0;
					this._resampleLast = mono;
				}
			}
		}

		/// <summary>满块交给写线程。队列满就丢这一块——丢音频比卡音频代价小得多。</summary>
		private void PublishPending()
		{
			if (this._readyCount >= this._ready.Length)
			{
				this._droppedBlocks++;
				this._pendingCount = 0;
				return;
			}
			this._ready[this._readyTail] = this._pending;
			this._readyTail = (this._readyTail + 1) % this._ready.Length;
			this._readyCount++;
			this._pending = (this._freeCount > 0) ? this._free[--this._freeCount] : null;
			this._pendingCount = 0;
			Monitor.Pulse(this._sync);
		}

		private static short ToPcm16(float value)
		{
			// 解调链偶尔会给出 NaN 或超出范围的样本，直接转会得到刺耳的爆音。
			if (float.IsNaN(value) || float.IsInfinity(value))
			{
				return 0;
			}
			float scaled = value * 32767f;
			if (scaled > 32767f)
			{
				return 32767;
			}
			if (scaled < -32768f)
			{
				return short.MinValue;
			}
			return (short)scaled;
		}

		private void WriterLoop()
		{
			while (true)
			{
				short[] data = null;
				lock (this._sync)
				{
					while (this._readyCount == 0 && !this._stopRequested)
					{
						Monitor.Wait(this._sync, 250);
					}
					if (this._readyCount == 0)
					{
						if (this._stopRequested)
						{
							break;
						}
						continue;
					}
					data = this._ready[this._readyHead];
					this._ready[this._readyHead] = null;
					this._readyHead = (this._readyHead + 1) % this._ready.Length;
					this._readyCount--;
				}
				this.WriteSamples(data, data.Length);
				lock (this._sync)
				{
					if (this._freeCount < this._free.Length)
					{
						this._free[this._freeCount++] = data;
					}
				}
			}
		}

		private void WriteSamples(short[] data, int count)
		{
			if (count <= 0 || this._stream == null || this._writeFailed)
			{
				return;
			}
			int bytes = count * 2;
			if (bytes > this._byteBuffer.Length)
			{
				bytes = this._byteBuffer.Length;
				count = bytes / 2;
			}
			// 小端：WAV 就是小端，而这台机器本来就是 x86，按字节拆不依赖 BitConverter 的平台差异。
			int peak = this._peakSample;
			for (int i = 0; i < count; i++)
			{
				short sample = data[i];
				int magnitude = (sample < 0) ? -sample : sample;
				if (magnitude > peak)
				{
					peak = magnitude;
				}
				this._byteBuffer[i * 2] = (byte)(sample & 0xFF);
				this._byteBuffer[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
			}
			this._peakSample = peak;
			try
			{
				this._stream.Write(this._byteBuffer, 0, bytes);
				this._dataBytes += bytes;
				this._framesWritten += count;
			}
			catch (Exception)
			{
				this._writeFailed = true;
			}
		}

		private void WriteHeader()
		{
			byte[] header = new byte[44];
			int rate = (int)Math.Round(this._sampleRate);
			A11yAudioRecorder.WriteAscii(header, 0, "RIFF");
			A11yAudioRecorder.WriteInt32(header, 4, 0);
			A11yAudioRecorder.WriteAscii(header, 8, "WAVE");
			A11yAudioRecorder.WriteAscii(header, 12, "fmt ");
			A11yAudioRecorder.WriteInt32(header, 16, 16);
			A11yAudioRecorder.WriteInt16(header, 20, 1);
			A11yAudioRecorder.WriteInt16(header, 22, 1);
			A11yAudioRecorder.WriteInt32(header, 24, rate);
			A11yAudioRecorder.WriteInt32(header, 28, rate * 2);
			A11yAudioRecorder.WriteInt16(header, 32, 2);
			A11yAudioRecorder.WriteInt16(header, 34, 16);
			A11yAudioRecorder.WriteAscii(header, 36, "data");
			A11yAudioRecorder.WriteInt32(header, 40, 0);
			this._stream.Write(header, 0, header.Length);
		}

		private static void WriteAscii(byte[] buffer, int offset, string text)
		{
			for (int i = 0; i < text.Length; i++)
			{
				buffer[offset + i] = (byte)text[i];
			}
		}

		private static void WriteInt32(byte[] buffer, int offset, int value)
		{
			buffer[offset] = (byte)(value & 0xFF);
			buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
			buffer[offset + 2] = (byte)((value >> 16) & 0xFF);
			buffer[offset + 3] = (byte)((value >> 24) & 0xFF);
		}

		private static void WriteInt16(byte[] buffer, int offset, short value)
		{
			buffer[offset] = (byte)(value & 0xFF);
			buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
		}

		/// <summary>
		/// 收尾：先让写线程把队列写完，再补最后半块，然后回填两个长度字段，最后改扩展名。
		/// 顺序不能反——先改名再回填，中间崩了就会留下一个"能播但时长是 0"的坏文件。
		/// </summary>
		public double StopAndClose()
		{
			this._enabled = false;
			lock (this._sync)
			{
				this._stopRequested = true;
				Monitor.PulseAll(this._sync);
			}
			if (this._writer != null && this._writer.IsAlive && !this._writer.Join(5000))
			{
				// 写线程卡在磁盘上没退：它随时可能继续往 _stream 和缓冲区里写。
				// 这时候再由 UI 线程补尾块、关流，写出来的是两股交错的脏样本，
				// 尾部还可能被截。整份判失败——FinalizeFile 见 _writeFailed 会删掉
				// 临时文件，用户听到的是「没录到」，不是一个能播却满是杂音的文件。
				this._writeFailed = true;
			}
			short[] tail = null;
			int tailCount = 0;
			lock (this._sync)
			{
				if (this._pending != null && this._pendingCount > 0)
				{
					tail = this._pending;
					tailCount = this._pendingCount;
					this._pendingCount = 0;
				}
			}
			if (!this._writeFailed && tail != null && tailCount > 0)
			{
				this.WriteSamples(tail, tailCount);
			}
			this.FinalizeFile();
			return (this._sampleRate > 0.0) ? (this._framesWritten / this._sampleRate) : 0.0;
		}

		private void FinalizeFile()
		{
			if (this._closed)
			{
				return;
			}
			this._closed = true;
			try
			{
				if (this._stream != null)
				{
					this._stream.Flush();
					this._stream.Seek(4L, SeekOrigin.Begin);
					byte[] riff = new byte[4];
					A11yAudioRecorder.WriteInt32(riff, 0, (int)(this._dataBytes + 36L));
					this._stream.Write(riff, 0, 4);
					this._stream.Seek(40L, SeekOrigin.Begin);
					byte[] data = new byte[4];
					A11yAudioRecorder.WriteInt32(data, 0, (int)this._dataBytes);
					this._stream.Write(data, 0, 4);
					this._stream.Flush();
					this._stream.Close();
					this._stream = null;
				}
				if (!File.Exists(this._tempPath))
				{
					return;
				}
				if (this._dataBytes <= 0 || this._writeFailed)
				{
					// 一个字节都没写进去，或者写盘中途出错：留下的是坏文件，
					// 与其让用户打开听见杂音，不如直接删掉并如实说"没录到"。
					File.Delete(this._tempPath);
					return;
				}
				if (File.Exists(this._finalPath))
				{
					File.Delete(this._finalPath);
				}
				File.Move(this._tempPath, this._finalPath);
			}
			catch (Exception)
			{
				this._writeFailed = true;
			}
		}

		public void Dispose()
		{
			if (!this._closed)
			{
				try
				{
					this.StopAndClose();
				}
				catch (Exception)
				{
				}
			}
			if (this._stream != null)
			{
				try
				{
					this._stream.Close();
				}
				catch (Exception)
				{
				}
				this._stream = null;
			}
		}
	}
}
