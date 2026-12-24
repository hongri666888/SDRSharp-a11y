using SDRSharp.Radio;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// 录音列表是否处于浏览状态。和收藏列表、信号列表一样是一层“软焦点”：
		/// 不移动真实焦点、不往 Tab 序里加停留点，靠 F10 进出。
		/// </summary>
		private bool _recordingListActive;

		/// <summary>录音列表光标，始终指向 _recordingListEntries 的下标。</summary>
		private int _recordingListCursor;

		/// <summary>
		/// 当前列表里的录音，按时间倒序。每次打开列表重新扫一遍目录：
		/// 录音文件只会越来越多，缓存一份就等于让用户看不到刚录的东西。
		/// </summary>
		private MainForm.A11yRecordingEntry[] _recordingListEntries = new MainForm.A11yRecordingEntry[0];

		/// <summary>
		/// 一条录音的元信息。全部来自文件名和 WAV 头，不加载音频数据。
		/// 录音攒到几百条时，为了念一句时长而把整段 PCM 读进内存是不可接受的：
		/// 一分钟 44.1 千赫单声道是 5 兆，一百条就是半 G。
		/// </summary>
		private sealed class A11yRecordingEntry
		{
			public string Path;
			public string FileName;
			public DateTime Time;
			public long FrequencyHz;
			public string ModeText;
			public double DurationSeconds;
			public bool DurationKnown;
		}

		/// <summary>
		/// F10：把录音文件夹里的文件列成一个可浏览的清单。
		///
		/// 做这个的原因和收藏列表同一类：Shift+R 只把资源管理器打开，往后的一切
		/// 就脱离程序了。录音攒到十几条，读屏用户要在文件列表里逐个听文件名、
		/// 再双击、再切回来，想连着核对刚录的几段非常折腾。
		///
		/// 按拍板结论，这里只做“找”，播放交给系统默认播放器（D-27-2 取乙）。
		/// 不自建音频栈：文件已是 44.1 千赫标准 PCM，任何播放器都直接能放。
		/// 也不与接收争设备——播放器是独立进程，接收照常进行（D-27-4 取甲）。
		/// </summary>
		private void ToggleRecordingList()
		{
			if (this._recordingListActive)
			{
				this.ExitRecordingList();
				return;
			}
			// 四个读屏区抢同一批方向键，进入一个必须退出其余四个。
			// 用不播报的重载：紧接着就播“录音列表，共几个”，不能先念一句“已退出”。
			if (this._spectrumReaderActive)
			{
				this.ExitSpectrumReader(false);
			}
			if (this._waterfallReaderActive)
			{
				this.ExitWaterfallReader(false);
			}
			if (this._signalListActive)
			{
				this.ExitSignalList(false);
			}
			if (this._favoriteListActive)
			{
				this.ExitFavoriteList(false);
			}
			this.RefreshRecordingList();
			int count = this._recordingListEntries.Length;
			if (count == 0)
			{
				// 空列表不进浏览状态：每个方向键都只能念“没有录音”，不如直接说下一步。
				// Shift+R 本来就能打开这个文件夹，用户就是按它进来的，不必再教一遍。
				this._accessibilityAnnouncer.Announce("录音文件夹里还没有录音，按 Ctrl 加 R 开始录", false);
				return;
			}
			this._recordingListActive = true;
			// 时间倒序，第 1 条就是刚录的那条，也是最可能想听的那条。
			this._recordingListCursor = 0;
			StringBuilder stringBuilder = new StringBuilder();
			// 光标文案本身就带“第 N 个，共 M 个”，开头不再重复一遍总数。
			stringBuilder.Append("录音列表，").Append(this.BuildRecordingListCursorText());
			stringBuilder.Append(this.OnceHint("recording-list", "。上下键浏览，Home 和 End 到两端，回车用系统播放器播放，F1 听快捷键，Escape 退出"));
			this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("REC LIST open count=" + count + " cursor=1 folder=" + this.ResolveRecordingFolder());
			}
		}

		/// <summary>退出录音列表。光标一并归零，下次进来从最新的一条重新开始。</summary>
		private void ExitRecordingList(bool announce = true)
		{
			if (!this._recordingListActive)
			{
				return;
			}
			this._recordingListActive = false;
			this._recordingListCursor = 0;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("REC LIST close count=" + this._recordingListEntries.Length);
			}
			if (announce)
			{
				this._accessibilityAnnouncer.Announce("已退出", false);
			}
		}

		/// <summary>
		/// 扫一遍录音目录，重建列表。目录可能有两个：默认的程序目录录音文件夹，
		/// 以及配置项指到别处、写不进去时用过的那个。两处都扫，同一个路径只算一次。
		/// 出错不抛：某个目录读不了就跳过，另一个还能用。
		/// </summary>
		private void RefreshRecordingList()
		{
			List<MainForm.A11yRecordingEntry> list = new List<MainForm.A11yRecordingEntry>();
			string[] folders = this.CollectRecordingFolders();
			for (int i = 0; i < folders.Length; i++)
			{
				string folder = folders[i];
				string[] files;
				try
				{
					if (!Directory.Exists(folder))
					{
						continue;
					}
					files = Directory.GetFiles(folder, "*.wav");
				}
				catch (Exception ex)
				{
					if (this._accessibilityAnnouncer.DiagEnabled)
					{
						this._accessibilityAnnouncer.Diag("REC LIST scan fail folder=" + folder + " ex=" + ex.GetType().Name);
					}
					continue;
				}
				for (int j = 0; j < files.Length; j++)
				{
					MainForm.A11yRecordingEntry entry = MainForm.ParseRecordingEntry(files[j]);
					if (entry != null)
					{
						list.Add(entry);
					}
				}
			}
			// 时间倒序。同一秒内录了两条时用文件名兜底，保证顺序稳定，不会每次打开都换。
			list.Sort(delegate(MainForm.A11yRecordingEntry left, MainForm.A11yRecordingEntry right)
			{
				int byTime = right.Time.CompareTo(left.Time);
				if (byTime != 0)
				{
					return byTime;
				}
				return string.Compare(right.FileName, left.FileName, StringComparison.OrdinalIgnoreCase);
			});
			this._recordingListEntries = list.ToArray();
			if (this._recordingListCursor >= this._recordingListEntries.Length)
			{
				this._recordingListCursor = this._recordingListEntries.Length - 1;
			}
			if (this._recordingListCursor < 0)
			{
				this._recordingListCursor = 0;
			}
		}

		/// <summary>收集所有可能的录音目录，去重后返回绝对路径。</summary>
		private string[] CollectRecordingFolders()
		{
			List<string> folders = new List<string>();
			this.AddRecordingFolder(folders, this.ResolveRecordingFolder());
			// 兜底目录与默认目录在绝大多数机器上是同一个，去重之后只扫一次。
			this.AddRecordingFolder(folders, this.ResolveRecordingFallbackFolder());
			this.AddRecordingFolder(folders, this._recorderLastFolder);
			return folders.ToArray();
		}

		private void AddRecordingFolder(List<string> folders, string folder)
		{
			if (string.IsNullOrEmpty(folder))
			{
				return;
			}
			string full;
			try
			{
				full = Path.GetFullPath(folder);
			}
			catch (Exception)
			{
				return;
			}
			for (int i = 0; i < folders.Count; i++)
			{
				if (string.Equals(folders[i], full, StringComparison.OrdinalIgnoreCase))
				{
					return;
				}
			}
			folders.Add(full);
		}

		/// <summary>
		/// 从文件名和 WAV 头拼出一条录音信息。文件名格式由录音器决定，是
		/// SDR-yyyyMMdd-HHmmss-{频率}MHz-{模式}.wav，纯 ASCII，不含短横线以外的分隔符。
		/// 解析不出来不算错：手动改过名字、或者从别处拷来的 wav，照样能列出来播放，
		/// 只是时间退回文件的修改时间，频率和模式留空。
		/// </summary>
		private static MainForm.A11yRecordingEntry ParseRecordingEntry(string path)
		{
			if (string.IsNullOrEmpty(path))
			{
				return null;
			}
			string fileName = Path.GetFileName(path);
			if (string.IsNullOrEmpty(fileName) || !fileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			MainForm.A11yRecordingEntry entry = new MainForm.A11yRecordingEntry();
			entry.Path = path;
			entry.FileName = fileName;
			entry.Time = DateTime.MinValue;
			entry.FrequencyHz = 0L;
			entry.ModeText = string.Empty;
			string stem = fileName.Substring(0, fileName.Length - 4);
			if (stem.StartsWith("SDR-", StringComparison.OrdinalIgnoreCase))
			{
				stem = stem.Substring(4);
			}
			string[] parts = stem.Split('-');
			if (parts.Length >= 4)
			{
				DateTime time;
				if (DateTime.TryParseExact(parts[0] + parts[1], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
				{
					entry.Time = time;
				}
				string frequencyText = parts[2];
				if (frequencyText.EndsWith("MHz", StringComparison.OrdinalIgnoreCase))
				{
					frequencyText = frequencyText.Substring(0, frequencyText.Length - 3);
				}
				double megahertz;
				if (double.TryParse(frequencyText, NumberStyles.Float, CultureInfo.InvariantCulture, out megahertz))
				{
					entry.FrequencyHz = (long)Math.Round(megahertz * 1000000.0);
				}
				entry.ModeText = parts[3];
			}
			if (entry.Time == DateTime.MinValue)
			{
				try
				{
					entry.Time = File.GetLastWriteTime(path);
				}
				catch (Exception)
				{
					entry.Time = DateTime.Now;
				}
			}
			double seconds;
			entry.DurationKnown = MainForm.TryReadWaveDuration(path, out seconds);
			entry.DurationSeconds = seconds;
			return entry;
		}

		/// <summary>
		/// 只读 WAV 头算时长，不碰音频数据。
		/// 遍历 RIFF 块找到 fmt 的字节率和 data 的长度，两者相除。
		/// 用 FileShare.ReadWrite 打开：正在录的文件也允许读，不会因为多一个人看就锁死。
		/// </summary>
		private static bool TryReadWaveDuration(string path, out double seconds)
		{
			seconds = 0.0;
			try
			{
				using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
				{
					long length = stream.Length;
					if (length < 44L)
					{
						return false;
					}
					byte[] header = new byte[12];
					if (stream.Read(header, 0, 12) != 12)
					{
						return false;
					}
					// RIFF .... WAVE
					if (header[0] != 0x52 || header[1] != 0x49 || header[2] != 0x46 || header[3] != 0x46)
					{
						return false;
					}
					if (header[8] != 0x57 || header[9] != 0x41 || header[10] != 0x56 || header[11] != 0x45)
					{
						return false;
					}
					long position = 12L;
					long byteRate = 0L;
					long dataSize = -1L;
					byte[] chunk = new byte[8];
					byte[] format = new byte[16];
					while (position + 8L <= length)
					{
						stream.Position = position;
						if (stream.Read(chunk, 0, 8) != 8)
						{
							break;
						}
						long size = (long)BitConverter.ToUInt32(chunk, 4);
						bool isFormat = chunk[0] == 0x66 && chunk[1] == 0x6D && chunk[2] == 0x74 && chunk[3] == 0x20;
						bool isData = chunk[0] == 0x64 && chunk[1] == 0x61 && chunk[2] == 0x74 && chunk[3] == 0x61;
						if (isFormat)
						{
							int want = (size < 16L) ? (int)size : 16;
							if (stream.Read(format, 0, want) < 12)
							{
								break;
							}
							// 字节率在 fmt 的第 8 到第 11 字节，比用采样率乘位深更省事。
							byteRate = (long)BitConverter.ToUInt32(format, 8);
						}
						else if (isData)
						{
							dataSize = size;
							break;
						}
						position += 8L + size + (size & 1L);
					}
					if (byteRate <= 0L || dataSize < 0L)
					{
						return false;
					}
					// 程序在录制途中被强杀会留下 data 长度没回填的文件（写得是 0）。
					// 这时按文件实际余量算，宁可念一个偏小的时长，也别报“时长未知”。
					long available = length - (position + 8L);
					if (dataSize <= 0L || dataSize > available)
					{
						dataSize = available;
					}
					if (dataSize <= 0L)
					{
						return false;
					}
					seconds = (double)dataSize / (double)byteRate;
					return true;
				}
			}
			catch (Exception)
			{
				return false;
			}
		}

		/// <summary>一条录音的念法：时间、频率、模式、时长，与拍板定下的四项一致。</summary>
		private string DescribeRecordingListEntry(int index)
		{
			if (index < 0 || index >= this._recordingListEntries.Length)
			{
				return string.Empty;
			}
			MainForm.A11yRecordingEntry entry = this._recordingListEntries[index];
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append(entry.Time.Month).Append("月").Append(entry.Time.Day).Append("日 ");
			stringBuilder.Append(entry.Time.Hour).Append("点").Append(entry.Time.Minute.ToString("00", CultureInfo.InvariantCulture)).Append("分");
			if (entry.FrequencyHz > 0L)
			{
				stringBuilder.Append('，').Append(this._accessibilityAnnouncer.FormatFrequency(entry.FrequencyHz));
			}
			if (!string.IsNullOrEmpty(entry.ModeText))
			{
				stringBuilder.Append('，').Append(this.DescribeRecordingMode(entry.ModeText));
			}
			stringBuilder.Append('，');
			if (entry.DurationKnown)
			{
				stringBuilder.Append("时长 ").Append(MainForm.FormatRecordingDuration(entry.DurationSeconds));
			}
			else
			{
				stringBuilder.Append("时长未知");
			}
			return stringBuilder.ToString();
		}

		/// <summary>
		/// 文件名里的模式缩写转成人话。
		/// 必须写全限定名 SDRSharp.Radio.DetectorType：MainForm 自己有一个同名属性，
		/// 类内裸写 DetectorType 会被绑到属性上，前一版就是这么报的 CS0176。
		/// </summary>
		private string DescribeRecordingMode(string modeText)
		{
			SDRSharp.Radio.DetectorType detector;
			if (Enum.TryParse<SDRSharp.Radio.DetectorType>(modeText, true, out detector))
			{
				return this.DescribeDetectorType(detector);
			}
			return modeText;
		}

		private string BuildRecordingListCursorText()
		{
			return "第 " + (this._recordingListCursor + 1) + " 个，共 " + this._recordingListEntries.Length + " 个，" + this.DescribeRecordingListEntry(this._recordingListCursor);
		}

		/// <summary>上下键移动光标。与另外两个列表一致：到两端不循环。</summary>
		private void MoveRecordingListCursor(int direction)
		{
			int count = this._recordingListEntries.Length;
			if (count == 0)
			{
				this._accessibilityAnnouncer.Announce("录音列表已空", false);
				return;
			}
			int cursor = this._recordingListCursor + direction;
			if (cursor < 0)
			{
				this._recordingListCursor = 0;
				this._accessibilityAnnouncer.Announce("已到列表开头，第 1 个，共 " + count + " 个，" + this.DescribeRecordingListEntry(0), false);
				return;
			}
			if (cursor >= count)
			{
				this._recordingListCursor = count - 1;
				this._accessibilityAnnouncer.Announce("已到列表末尾，第 " + count + " 个，共 " + count + " 个，" + this.DescribeRecordingListEntry(count - 1), false);
				return;
			}
			this._recordingListCursor = cursor;
			// 方向键延后送出，避开读屏软件把方向键的即时处理当成语音中断，与另外两个列表同款。
			this._accessibilityAnnouncer.AnnounceDelayed(this.BuildRecordingListCursorText(), MainForm.SpectrumKeyDelayMs);
		}

		private void JumpRecordingListEdge(bool toLast)
		{
			int count = this._recordingListEntries.Length;
			if (count == 0)
			{
				this._accessibilityAnnouncer.Announce("录音列表已空", false);
				return;
			}
			this._recordingListCursor = toLast ? (count - 1) : 0;
			this._accessibilityAnnouncer.Announce(this.BuildRecordingListCursorText(), false);
		}

		/// <summary>
		/// 回车或空格：把光标这一条交给系统默认播放器。
		/// 播完不退出列表，也不停接收——连着核对几段时不该每播一次就重来一遍。
		/// 播放器起不来（没关联、被策略拦掉）时明确说打不开，不让用户对着静音猜。
		/// </summary>
		private void PlayRecordingListCursor()
		{
			int count = this._recordingListEntries.Length;
			if (count == 0)
			{
				this._accessibilityAnnouncer.Announce("录音列表已空", false);
				return;
			}
			if (this._recordingListCursor < 0 || this._recordingListCursor >= count)
			{
				this._recordingListCursor = 0;
			}
			MainForm.A11yRecordingEntry entry = this._recordingListEntries[this._recordingListCursor];
			int shown = this._recordingListCursor + 1;
			if (!File.Exists(entry.Path))
			{
				// 列表是打开那一刻扫的，文件可能刚被删掉或被挪走。
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("REC LIST play missing file=" + entry.FileName);
				}
				this._accessibilityAnnouncer.Announce("这个文件已经不在了，可能被删除或移走，列表已刷新", false);
				this.RefreshRecordingList();
				if (this._recordingListEntries.Length == 0)
				{
					this.ExitRecordingList(false);
					this._accessibilityAnnouncer.Announce("录音列表已空", false);
				}
				return;
			}
			try
			{
				System.Diagnostics.Process.Start(entry.Path);
			}
			catch (Exception ex)
			{
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("REC LIST play fail file=" + entry.FileName + " ex=" + ex.GetType().Name + " msg=" + ex.Message);
				}
				this._accessibilityAnnouncer.Announce("打不开这个录音，系统里可能没有关联播放器，按 Shift 加 R 打开文件夹手动处理", false);
				return;
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("REC LIST play index=" + shown + " file=" + entry.FileName
					+ " duration=" + ((entry.DurationKnown) ? entry.DurationSeconds.ToString("0.000", CultureInfo.InvariantCulture) : "unknown"));
			}
			this._accessibilityAnnouncer.Announce("正在播放第 " + shown + " 个，" + this.DescribeRecordingListEntry(this._recordingListCursor), false);
		}
	}
}
