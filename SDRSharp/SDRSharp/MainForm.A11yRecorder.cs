using SDRSharp.Radio;
using System;
using System.Globalization;
using System.IO;
using System.Threading;

namespace SDRSharp
{
	public partial class MainForm
	{
		// 录音默认值。这些都可以在 SDRSharp.exe.Config 里改，不用重新编译。
		private const int RecorderMaxMinutesDefault = 60;
		private const int RecorderMinFreeMegabytes = 500;
		private const int RecorderDiskCheckMs = 60000;
		private const double RecorderSampleRateFallback = 48000.0;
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
				this.StopRecordingAndAnnounce(null);
				return;
			}
			this.StartRecordingForKeyboard();
		}

		private void StartRecordingForKeyboard()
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
			string folder = this.ResolveRecordingFolder();
			long freeMegabytes = MainForm.GetFreeMegabytes(folder);
			if (freeMegabytes >= 0 && freeMegabytes < RecorderMinFreeMegabytes)
			{
				this._accessibilityAnnouncer.Announce("磁盘剩余空间不足 " + RecorderMinFreeMegabytes + " 兆，无法开始录音，请先清理磁盘", false);
				return;
			}
			long frequency = this.Frequency;
			DetectorType detector = this._vfo.DetectorType;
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
				// 程序目录不可写（以后装到 Program Files 就会这样）时退到"我的音乐"，
				// 换一个能写的地方继续，而不是让用户自己去找原因。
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
			this._hookManager.RegisterStreamHook(recorder, ProcessorType.FilteredAudioOutput);
			this._audioRecorder = recorder;
			this._recorderLastFolder = folder;
			this._recorderLastDiskCheckTick = Environment.TickCount;
			if (this._recorderTimer != null)
			{
				this._recorderTimer.Start();
			}
			this.RecorderDiag("REC start path=" + path + " rate=" + sampleRate.ToString("0", CultureInfo.InvariantCulture)
				+ " max=" + maxMinutes + "min mode=" + detector.ToString());
			string mode = this.DescribeDemodulator();
			if (string.IsNullOrEmpty(mode))
			{
				mode = detector.ToString();
			}
			this._accessibilityAnnouncer.Announce("开始录音，" + this._accessibilityAnnouncer.FormatFrequency(frequency) + "，" + mode + "。再按 Ctrl 加 R 停止", false);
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
				+ " saved=" + (savedPath == null ? "0" : "1") + " reason=" + (reason == null ? "manual" : reason));
			string duration = MainForm.FormatRecordingDuration(seconds);
			if (string.IsNullOrEmpty(savedPath))
			{
				this._accessibilityAnnouncer.Announce((reason == null ? string.Empty : reason + "，") + "录音没有录到内容，没有生成文件", false);
				return;
			}
			// 念实际落盘的那个目录，不念"程序目录"这种想当然的说法：
			// 程序目录写不进时会退到"我的音乐"，那时再念程序目录就是骗人。
			string folder = null;
			try
			{
				folder = Path.GetDirectoryName(savedPath);
			}
			catch (Exception)
			{
				folder = null;
			}
			string where = this.OnceHint("recording-path", string.IsNullOrEmpty(folder) ? string.Empty : "，文件在 " + folder + " 里，按 Ctrl 加 Shift 加 R 打开");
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
			if (liveRate > 1000.0 && Math.Abs(liveRate - recorder.SampleRateValue) > 1.0)
			{
				// 换带宽或换模式会把采样率改掉，同一个文件继续写下去音调就不对了。
				// 重采样接续的代价远大于"停下来重录一遍"，这里选择停。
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
			if (recorder.DroppedBlocks > 0 && !recorder.OverflowAnnounced)
			{
				recorder.OverflowAnnounced = true;
				this.RecorderDiag("REC overflow dropped=" + recorder.DroppedBlocks);
				this._accessibilityAnnouncer.AnnounceBackground("录音缓冲区溢出，刚才可能丢了一小段");
			}
		}

		/// <summary>Ctrl+Shift+R：打开录音目录。第一次用的时候连目录一起建出来。</summary>
		private void OpenRecordingFolderForKeyboard()
		{
			// 优先开"刚才实际用的那个目录"：程序目录写不进时录音退到了"我的音乐"，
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

		private string ResolveRecordingFallbackFolder()
		{
			string music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
			if (string.IsNullOrEmpty(music))
			{
				music = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			}
			if (string.IsNullOrEmpty(music))
			{
				return Path.GetTempPath();
			}
			return Path.Combine(music, "SDR录音");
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
	/// 线程模型：Process 在音频线程被回调，只做"降混 + 写进预分配块"，绝不碰磁盘；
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
		private double _maxSeconds;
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

		public A11yAudioRecorder(double sampleRate, string finalPath, double maxSeconds)
		{
			this._sampleRate = (sampleRate > 1000.0) ? sampleRate : 48000.0;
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
				for (int i = 0; i + 1 < length; i += 2)
				{
					float value = (buffer[i] + buffer[i + 1]) * 0.5f;
					this._pending[this._pendingCount++] = A11yAudioRecorder.ToPcm16(value);
					if (this._pendingCount >= BlockSamples)
					{
						this.PublishPending();
						if (this._pending == null)
						{
							return;
						}
					}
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
			for (int i = 0; i < count; i++)
			{
				this._byteBuffer[i * 2] = (byte)(data[i] & 0xFF);
				this._byteBuffer[i * 2 + 1] = (byte)((data[i] >> 8) & 0xFF);
			}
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
			if (this._writer != null && this._writer.IsAlive)
			{
				this._writer.Join(5000);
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
			if (tail != null && tailCount > 0)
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
