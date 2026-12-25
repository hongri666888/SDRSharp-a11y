using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SDRSharp
{
	public partial class MainForm
	{
		// 上次扫描结果自动落盘：每次扫描结束写一份，下次启动按 Ctrl+Shift+6 还能调出来。
		// 放在程序目录的「信号列表」文件夹里，与 Ctrl+Shift+E 的手动导出同处；
		// 文件名固定，只存最近一次，不越攒越多。
		private const string ScanStoreFolderName = "信号列表";
		private const string ScanStoreFileName = "上次扫描.txt";

		private string ResolveScanStoreFile()
		{
			return Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, MainForm.ScanStoreFolderName), MainForm.ScanStoreFileName);
		}

		/// <summary>
		/// 扫描结果进了信号列表就顺手存一份。只存扫描来源（实时快照 F8 不存），
		/// 空结果不覆盖：一次没扫到信号，把上次辛苦扫出来的结果抹掉太可惜。
		/// 先写 .tmp 再替换，断电或崩溃不会留下半截文件。
		/// 失败只记诊断日志不打断扫描播报——扫描结束那句更重要。
		/// </summary>
		private void SaveScanResultsToDisk()
		{
			int count = this._signalListFrequencies.Length;
			if (count <= 0 || this._signalListSource != MainForm.SignalListSource.Scan)
			{
				return;
			}
			string path = this.ResolveScanStoreFile();
			string temp = path + ".tmp";
			try
			{
				string directory = Path.GetDirectoryName(path);
				if (!string.IsNullOrEmpty(directory))
				{
					Directory.CreateDirectory(directory);
				}
				DateTime taken = (this._signalListSnapshotAt == DateTime.MinValue) ? DateTime.Now : this._signalListSnapshotAt;
				bool byFrequency = (this._signalListSort == MainForm.SignalListSort.Frequency);
				StringBuilder builder = new StringBuilder();
				builder.Append("# SDR# 上次扫描结果（程序自动维护，每次扫描结束覆盖）\r\n");
				builder.Append("# 数据时间：").Append(taken.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\r\n");
				builder.Append("# 排序：").Append(byFrequency ? "频率" : "强度").Append("\r\n");
				builder.Append("# 条数：").Append(count).Append("\r\n");
				builder.Append("# 列：频率(赫)\t高出底噪(分贝)\r\n");
				for (int i = 0; i < count; i++)
				{
					builder.Append(this._signalListFrequencies[i].ToString(CultureInfo.InvariantCulture)).Append('\t');
					float level = (i < this._signalListLevels.Length) ? this._signalListLevels[i] : float.NaN;
					if (!float.IsNaN(level))
					{
						builder.Append(level.ToString("0.0", CultureInfo.InvariantCulture));
					}
					builder.Append("\r\n");
				}
				File.WriteAllText(temp, builder.ToString(), new UTF8Encoding(false));
				if (File.Exists(path))
				{
					try
					{
						File.Replace(temp, path, null);
					}
					catch (Exception)
					{
						File.Copy(temp, path, true);
						File.Delete(temp);
					}
				}
				else
				{
					File.Move(temp, path);
				}
				if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("SCANSTORE save count=" + count + " sort=" + (byFrequency ? "frequency" : "strength"));
				}
			}
			catch (Exception ex)
			{
				try
				{
					if (File.Exists(temp))
					{
						File.Delete(temp);
					}
				}
				catch (Exception)
				{
				}
				if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("SCANSTORE save fail " + ex.GetType().Name + ": " + ex.Message);
				}
			}
		}

		/// <summary>
		/// 读回上次扫描结果。返回 false 表示文件不存在或读坏了；
		/// corrupt 区分「还没有」与「有但读不出来」，对用户的说法不一样。
		/// 文件格式：井号开头是注释与表头，数据行是 频率(赫)\t高出底噪(分贝)。
		/// </summary>
		private bool ReadScanResultsFromDisk(out long[] frequencies, out float[] levels, out DateTime taken, out MainForm.SignalListSort sort, out bool corrupt)
		{
			frequencies = new long[0];
			levels = new float[0];
			taken = DateTime.MinValue;
			sort = MainForm.SignalListSort.Strength;
			corrupt = false;
			string path = this.ResolveScanStoreFile();
			try
			{
				if (!File.Exists(path))
				{
					return false;
				}
				List<long> listFrequencies = new List<long>();
				List<float> listLevels = new List<float>();
				string[] lines = File.ReadAllLines(path, Encoding.UTF8);
				for (int i = 0; i < lines.Length; i++)
				{
					string line = lines[i].Trim();
					if (line.Length == 0)
					{
						continue;
					}
					if (line.StartsWith("#", StringComparison.Ordinal))
					{
						if (line.StartsWith("# 数据时间：", StringComparison.Ordinal))
						{
							DateTime parsed;
							if (DateTime.TryParseExact(line.Substring("# 数据时间：".Length).Trim(), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
							{
								taken = parsed;
							}
						}
						else if (line.StartsWith("# 排序：", StringComparison.Ordinal))
						{
							sort = line.Substring("# 排序：".Length).Trim().StartsWith("频率", StringComparison.Ordinal)
								? MainForm.SignalListSort.Frequency
								: MainForm.SignalListSort.Strength;
						}
						continue;
					}
					string[] parts = lines[i].Split('\t');
					long frequency;
					if (parts.Length < 1 || !long.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out frequency) || frequency <= 0L)
					{
						corrupt = true;
						continue;
					}
					float level = float.NaN;
					if (parts.Length > 1 && parts[1].Trim().Length > 0)
					{
						float parsedLevel;
						if (float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsedLevel))
						{
							level = parsedLevel;
						}
					}
					listFrequencies.Add(frequency);
					listLevels.Add(level);
					if (listFrequencies.Count >= MainForm.SignalListMaxCount)
					{
						break;
					}
				}
				frequencies = listFrequencies.ToArray();
				levels = listLevels.ToArray();
				return true;
			}
			catch (Exception ex)
			{
				corrupt = true;
				if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("SCANSTORE open fail " + ex.GetType().Name + ": " + ex.Message);
				}
				return false;
			}
		}

		/// <summary>
		/// Ctrl+Shift+6：调出上次扫描结果（跨重启留存）。
		/// 打开后的交互与刚扫完完全相同：上下键浏览、空格调到此处、L 排序、A 入收藏、E 导出。
		/// 空白键位里 2/4/5/6 还空着，取 6 与 7/8 门限、9 清空同在数字键一列，好记。
		/// </summary>
		private void OpenLastScanResultsForKeyboard()
		{
			if (this._scanActive)
			{
				this._accessibilityAnnouncer.Announce("扫描进行中，请先按 Escape 或 F9 结束扫描", false);
				return;
			}
			if (this._tourListening)
			{
				this._accessibilityAnnouncer.Announce("巡听进行中，请先按 F9 或 Escape 结束巡听", false);
				return;
			}
			long[] frequencies;
			float[] levels;
			DateTime taken;
			MainForm.SignalListSort sort;
			bool corrupt;
			bool exists = this.ReadScanResultsFromDisk(out frequencies, out levels, out taken, out sort, out corrupt);
			if (!exists)
			{
				if (corrupt)
				{
					if (this._accessibilityAnnouncer.DiagEnabled)
					{
						this._accessibilityAnnouncer.Diag("SCANSTORE open corrupt");
					}
					this._accessibilityAnnouncer.Announce("上次扫描结果读不出来，按 F9 重新扫描一次就会覆盖它", false);
				}
				else
				{
					if (this._accessibilityAnnouncer.DiagEnabled)
					{
						this._accessibilityAnnouncer.Diag("SCANSTORE open missing");
					}
					this._accessibilityAnnouncer.Announce("还没有保存的扫描结果，按 F9 扫描一次就会自动保存", false);
				}
				return;
			}
			// 读得到才退出其他读屏区：读不到时别把用户正在听的实时列表顺手关掉。
			if (this._spectrumReaderActive)
			{
				this.ExitSpectrumReader(false);
			}
			if (this._waterfallReaderActive)
			{
				this.ExitWaterfallReader(false);
			}
			if (this._favoriteListActive)
			{
				this.ExitFavoriteList(false);
			}
			if (this._recordingListActive)
			{
				this.ExitRecordingList(false);
			}
			if (this._signalListActive)
			{
				this.ExitSignalList(false);
			}
			this._signalListFrequencies = frequencies;
			this._signalListLevels = levels;
			// 与刚扫完同一口径：扫描结果存的是「高出底噪多少」，没有统一底噪可减。
			this._signalListNoiseDb = float.NaN;
			this._signalListSnapshotMade = true;
			this._signalListSnapshotAt = (taken == DateTime.MinValue) ? DateTime.Now : taken;
			this._signalListCursor = 0;
			this._signalListSource = MainForm.SignalListSource.Scan;
			this._signalListSort = sort;
			this.ApplySignalListSort();
			this._signalListActive = true;
			if (frequencies.Length == 0)
			{
				this._accessibilityAnnouncer.Announce("上次扫描结果里没有信号", false);
				return;
			}
			bool byFrequency = (this._signalListSort == MainForm.SignalListSort.Frequency);
			StringBuilder text = new StringBuilder();
			text.Append("上次扫描结果，共 ").Append(frequencies.Length).Append(" 个");
			if (taken != DateTime.MinValue)
			{
				text.Append("，数据时间 ").Append(this.DescribeScanStoreTime(taken));
			}
			text.Append(byFrequency ? "，最低的是 " : "，最强的是 ").Append(this.DescribeSignalListEntry(0));
			string hint = this.OnceHint("signal-list", "。上下键浏览，空格调到此处，Escape 退出");
			text.Append(hint ?? "。上下键浏览，空格调到此处，Escape 退出");
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SCANSTORE open count=" + frequencies.Length + " sort=" + (byFrequency ? "frequency" : "strength"));
			}
			this._accessibilityAnnouncer.Announce(text.ToString(), false);
		}

		/// <summary>数据时间说法：当天只念时分，跨天补上月日；不补零，读屏不念成「零三」。</summary>
		private string DescribeScanStoreTime(DateTime at)
		{
			string clock = at.Hour + " 点 " + at.Minute + " 分";
			if (at.Date == DateTime.Now.Date)
			{
				return clock;
			}
			return at.Month + " 月 " + at.Day + " 日 " + clock;
		}
	}
}
