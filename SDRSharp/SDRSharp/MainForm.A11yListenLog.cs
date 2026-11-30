using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace SDRSharp
{
	public partial class MainForm
	{
		// 收听日志（M35）：常开，事后回看"什么时候听过什么"，并能和录音文件名、
		// 收藏台名对上。有意不用定时器也不开新线程：复用频谱定时器每秒比对一次，
		// 频率或模式真的变了才结算上一段。这样扫描过程中几十毫秒一个频点根本记不进来
		// ——扫描不是收听，中间那些点也没人真在听。

		private const int ListenLogSampleTicks = 50;
		private const double ListenLogMinSeconds = 10.0;

		/// <summary>
		/// 开关只读一次。这是静态只读字段而不是每次查配置：这个判定每秒都要问一次，
		/// 每秒读一次文件毫无意义。与 SpikeDropDb 的做法一致。
		/// </summary>
		private static readonly int ListenLogSwitch = SDRSharp.Radio.Utils.GetIntSetting("A11y.ListenLog", 1);

		private int _listenLogTicks;
		private bool _listenLogSegmentOpen;
		private long _listenLogFrequency;
		private SDRSharp.Radio.DetectorType _listenLogDetector;
		private DateTime _listenLogStarted;
		private string _listenLogName;
		private string _listenLogVerdict;

		private static bool ListenLogEnabled()
		{
			return MainForm.ListenLogSwitch != 0;
		}

		private string ResolveListenLogFolder()
		{
			// 和录音、收藏同一个原则：数据待在程序目录里，整个目录拷到别的电脑也跟着走。
			return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "收听日志");
		}

		private string ResolveListenLogPath(DateTime when)
		{
			string name = "收听日志-" + when.ToString("yyyyMM", CultureInfo.InvariantCulture) + ".txt";
			return Path.Combine(this.ResolveListenLogFolder(), name);
		}

		/// <summary>
		/// 由既有的二十毫秒频谱定时器驱动。停止接收时把当前段结算掉：
		/// 用户关掉接收就是真的不听了，那一段的时长到此为止。
		/// </summary>
		private void ListenLogTick()
		{
			this._listenLogTicks++;
			if (this._listenLogTicks < MainForm.ListenLogSampleTicks)
			{
				return;
			}
			this._listenLogTicks = 0;
			if (!MainForm.ListenLogEnabled())
			{
				return;
			}
			if (this._streamControl == null || !this._streamControl.IsPlaying)
			{
				this.CloseListenLogSegment(DateTime.Now);
				return;
			}
			long frequency = this.Frequency;
			SDRSharp.Radio.DetectorType detector = this._vfo.DetectorType;
			if (!this._listenLogSegmentOpen)
			{
				this.OpenListenLogSegment(frequency, detector, DateTime.Now);
				return;
			}
			// 段内每秒取一次判语。不能等结算时再读：那时候频率已经变了，
			// 读到的是新频点的电平，记进去就是假的。
			float level;
			string reason;
			if (this.TryReadTunedSignalLevel(out level, out reason))
			{
				string verdict = this.DescribeLevel(level);
				if (verdict != null)
				{
					this._listenLogVerdict = verdict;
				}
			}
			if (frequency != this._listenLogFrequency || detector != this._listenLogDetector)
			{
				this.CloseListenLogSegment(DateTime.Now);
				this.OpenListenLogSegment(frequency, detector, DateTime.Now);
			}
		}

		private void OpenListenLogSegment(long frequency, SDRSharp.Radio.DetectorType detector, DateTime now)
		{
			this._listenLogSegmentOpen = true;
			this._listenLogFrequency = frequency;
			this._listenLogDetector = detector;
			this._listenLogStarted = now;
			this._listenLogName = this.FindFavoriteNameForLog(frequency, detector);
			this._listenLogVerdict = null;
		}

		/// <summary>
		/// 结算上一段。不足十秒的不写：按一下方向键路过一个频点，不该在日志里留痕。
		/// 先关段再判时长，是为了无论写不写都只结算一次。
		/// </summary>
		private void CloseListenLogSegment(DateTime now)
		{
			if (!this._listenLogSegmentOpen)
			{
				return;
			}
			this._listenLogSegmentOpen = false;
			double seconds = (now - this._listenLogStarted).TotalSeconds;
			if (seconds < MainForm.ListenLogMinSeconds)
			{
				return;
			}
			this.WriteListenLogLine(this._listenLogFrequency, this._listenLogDetector,
				this._listenLogName, "停留", seconds, this._listenLogVerdict);
		}

		/// <summary>
		/// 守听的出现与消失单独记一行。这里不受三十秒播报节流影响：日志记的是事实，
		/// 播报可以省，记录不该省——用户既然开了守听，就是想让这些时刻留下痕迹。
		/// 时长记"等了多少秒才出现"，比记 0 秒有用。
		/// </summary>
		private void NoteListenLogWatchEvent(bool appeared)
		{
			if (!MainForm.ListenLogEnabled())
			{
				return;
			}
			float level;
			string reason;
			string verdict = null;
			if (this.TryReadTunedSignalLevel(out level, out reason))
			{
				verdict = this.DescribeLevel(level);
			}
			long frequency = this.Frequency;
			SDRSharp.Radio.DetectorType detector = this._vfo.DetectorType;
			double seconds = this._listenLogSegmentOpen ? (DateTime.Now - this._listenLogStarted).TotalSeconds : 0.0;
			this.WriteListenLogLine(frequency, detector,
				this.FindFavoriteNameForLog(frequency, detector),
				appeared ? "守听出现" : "守听消失", seconds, verdict);
		}

		private string FindFavoriteNameForLog(long frequency, SDRSharp.Radio.DetectorType detector)
		{
			if (this._favoriteStations == null)
			{
				return string.Empty;
			}
			for (int i = 0; i < this._favoriteStations.Count; i++)
			{
				MainForm.FavoriteStation station = this._favoriteStations[i];
				if (station.Frequency != frequency)
				{
					continue;
				}
				// 只有模式的收藏才比模式：没记模式的收藏对任何模式都算数。
				if (station.HasMode && station.Mode != detector)
				{
					continue;
				}
				return string.IsNullOrEmpty(station.Name) ? string.Empty : station.Name;
			}
			return string.Empty;
		}

		/// <summary>
		/// 导出用：只看频率，不看模式。文件里逐条没有模式可对，
		/// 能认出「这个频率我起过名」就够了；同一频率有多条收藏时取第一条有名字的。
		/// </summary>
		private string FindFavoriteNameByFrequency(long frequency)
		{
			if (this._favoriteStations == null)
			{
				return string.Empty;
			}
			for (int i = 0; i < this._favoriteStations.Count; i++)
			{
				MainForm.FavoriteStation station = this._favoriteStations[i];
				if (station.Frequency == frequency && !string.IsNullOrEmpty(station.Name))
				{
					return station.Name;
				}
			}
			return string.Empty;
		}

		private void WriteListenLogLine(long frequency, SDRSharp.Radio.DetectorType detector,
			string stationName, string source, double seconds, string verdict)
		{
			StringBuilder line = new StringBuilder();
			// 这行在段落结束时才写，但「时间」列要的是这一段开始听的那一刻：
			// 十秒以上的段落，两者差整整一个时长，事后按时间对频点会全部错位。
			DateTime startedAt = (seconds > 0.0) ? DateTime.Now.AddSeconds(-seconds) : DateTime.Now;
			line.Append(startedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
			line.Append(" | ").Append(frequency.ToString(CultureInfo.InvariantCulture));
			line.Append(" | ").Append(detector.ToString());
			line.Append(" | ").Append(MainForm.StripDetectorPrefix(detector, this.DescribeDetectorName(detector)));
			line.Append(" | ").Append(string.IsNullOrEmpty(stationName) ? "-" : stationName);
			line.Append(" | ").Append(source);
			line.Append(" | ").Append(MainForm.FormatRecordingDuration(seconds));
			line.Append(" | ").Append(string.IsNullOrEmpty(verdict) ? "未知" : verdict);
			this.AppendListenLogLine(line.ToString());
		}

		/// <summary>
		/// 追加一行，第一次写文件时先补两行说明。UTF-8 无 BOM、CRLF、追加写：
		/// 记事本能直接打开，也不影响以后用脚本解析。
		/// </summary>
		private void AppendListenLogLine(string line)
		{
			string path = this.ResolveListenLogPath(DateTime.Now);
			try
			{
				string folder = Path.GetDirectoryName(path);
				if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
				{
					Directory.CreateDirectory(folder);
				}
				StringBuilder text = new StringBuilder();
				if (!File.Exists(path))
				{
					text.Append("# SDR# 收听日志，竖线分隔，一行一段。可以随时用记事本打开或删除。").Append("\r\n");
					text.Append("# 时间 | 频率(Hz) | 模式 | 模式名 | 台名 | 来源 | 时长 | 判语").Append("\r\n");
				}
				text.Append(line).Append("\r\n");
				File.AppendAllText(path, text.ToString(), new UTF8Encoding(false));
			}
			catch (Exception ex)
			{
				// 日志写不进磁盘不该影响收听。只留一条诊断，不弹窗、不播报：
				// 为了一条备忘把正在听的东西打断，是本末倒置。
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("LISTENLOG write fail path=" + path + " ex=" + ex.GetType().Name);
				}
			}
		}

		/// <summary>
		/// Ctrl 加 Shift 加 3：只念摘要，不弹窗、不打开文件。
		/// </summary>
		private void AnnounceListenLogSummary()
		{
			string folder = this.ResolveListenLogFolder();
			string path = this.ResolveListenLogPath(DateTime.Now);
			if (!File.Exists(path))
			{
				this._accessibilityAnnouncer.Announce("收听日志还没有记录。在一个频率上停留满十秒就会记一条，文件在 " + folder + " 里", false);
				return;
			}
			int todayCount = 0;
			string lastRow = null;
			string todayPrefix = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
			try
			{
				using (StreamReader reader = new StreamReader(path, Encoding.UTF8))
				{
					string row;
					while ((row = reader.ReadLine()) != null)
					{
						if (row.Length == 0 || row[0] == '#')
						{
							continue;
						}
						lastRow = row;
						if (row.StartsWith(todayPrefix, StringComparison.Ordinal))
						{
							todayCount++;
						}
					}
				}
			}
			catch (Exception ex)
			{
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("LISTENLOG read fail path=" + path + " ex=" + ex.GetType().Name);
				}
				this._accessibilityAnnouncer.Announce("收听日志读不出来，文件在 " + folder + " 里", false);
				return;
			}
			StringBuilder text = new StringBuilder();
			if (todayCount <= 0)
			{
				text.Append("收听日志今天还没有记录");
			}
			else
			{
				text.Append("收听日志今天记了 ").Append(todayCount).Append(" 条");
			}
			if (!string.IsNullOrEmpty(lastRow))
			{
				text.Append("。最后一次是 ").Append(this.DescribeListenLogRow(lastRow));
			}
			text.Append("。文件在 ").Append(folder).Append(" 里");
			this._accessibilityAnnouncer.Announce(text.ToString(), false);
		}

		/// <summary>
		/// 把一行日志念成人话。时间从"14:32:07"转成"14 点 32 分"，
		/// 否则读屏会把冒号念成"冒号"，整句听起来像在念代码。
		/// </summary>
		private string DescribeListenLogRow(string row)
		{
			string[] parts = row.Split('|');
			if (parts.Length < 7)
			{
				return row;
			}
			for (int i = 0; i < parts.Length; i++)
			{
				parts[i] = parts[i].Trim();
			}
			string timeText = parts[0];
			int space = parts[0].IndexOf(' ');
			if (space > 0 && parts[0].Length >= space + 6)
			{
				int hour;
				int minute;
				if (int.TryParse(parts[0].Substring(space + 1, 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out hour)
					&& int.TryParse(parts[0].Substring(space + 4, 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out minute))
				{
					timeText = hour + " 点 " + minute + " 分";
				}
			}
			long frequency;
			if (!long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out frequency))
			{
				frequency = 0L;
			}
			StringBuilder text = new StringBuilder();
			text.Append(timeText);
			if (frequency > 0)
			{
				text.Append("，").Append(this._accessibilityAnnouncer.FormatFrequency(frequency));
			}
			string modeText = (parts.Length > 3) ? parts[3] : string.Empty;
			if (parts.Length > 2 && !string.IsNullOrEmpty(parts[2]))
			{
				// 老行是「WFM | WFM 宽带调频」，新行是「WFM | 宽带调频」，
				// 这里统一念成全名，也不重复。
				string modePrefix = parts[2] + " ";
				if (string.IsNullOrEmpty(modeText))
				{
					modeText = parts[2];
				}
				else if (!modeText.StartsWith(modePrefix, StringComparison.Ordinal))
				{
					modeText = modePrefix + modeText;
				}
			}
			if (!string.IsNullOrEmpty(modeText))
			{
				text.Append("，").Append(modeText);
			}
			if (parts.Length > 4 && !string.IsNullOrEmpty(parts[4]) && parts[4] != "-")
			{
				text.Append("，").Append(parts[4]);
			}
			if (parts.Length > 5 && !string.IsNullOrEmpty(parts[5]) && parts[5] != "停留")
			{
				text.Append("，").Append(parts[5]);
			}
			if (parts.Length > 6 && !string.IsNullOrEmpty(parts[6]))
			{
				text.Append("，").Append(parts[6]);
			}
			if (parts.Length > 7 && !string.IsNullOrEmpty(parts[7]) && parts[7] != "未知")
			{
				text.Append("，").Append(parts[7]);
			}
			return text.ToString();
		}

		/// <summary>
		/// 由枚举反查界面上的模式名，和 DescribeDemodulator 走同一份可访问名称，
		/// 所以日志里写的和耳朵听到的永远是一个词。
		/// </summary>
		private string DescribeDetectorName(SDRSharp.Radio.DetectorType detector)
		{
			RadioButton[] buttons = new RadioButton[]
			{
				this.wfmRadioButton,
				this.nfmRadioButton,
				this.amRadioButton,
				this.usbRadioButton,
				this.lsbRadioButton,
				this.dsbRadioButton,
				this.cwRadioButton,
				this.rawRadioButton
			};
			for (int i = 0; i < buttons.Length; i++)
			{
				if (buttons[i] == null)
				{
					continue;
				}
				if (this.GetModeForRadioButton(buttons[i]) != detector)
				{
					continue;
				}
				string name = buttons[i].AccessibleName;
				return string.IsNullOrEmpty(name) ? buttons[i].Text : name;
			}
			return detector.ToString();
		}

		/// <summary>
		/// 写文件时去掉开头的枚举缩写。可访问名是「WFM 宽带调频」，而第三列
		/// 已经单独写了 WFM，照抄进去一行里就有两个 WFM。名字若只有缩写，
		/// 原样留着，别把这一格写空。
		/// </summary>
		private static string StripDetectorPrefix(SDRSharp.Radio.DetectorType detector, string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				return string.Empty;
			}
			string prefix = detector.ToString() + " ";
			if (name.StartsWith(prefix, StringComparison.Ordinal))
			{
				string trimmed = name.Substring(prefix.Length).Trim();
				if (trimmed.Length > 0)
				{
					return trimmed;
				}
			}
			return name;
		}
	}
}
