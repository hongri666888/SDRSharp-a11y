using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// Ctrl+Shift+E：把当前信号列表存成文本文件，落在程序目录的 TestLogs 下。
		/// 扫描结果是整段波段的沉淀，只要再按一次 F8 就被实时快照覆盖，程序一退出更是什么都不剩；
		/// 明眼人可以截屏留档，读屏用户只能靠这个把结果落到磁盘上。
		/// 内容与列表同源：同一份快照、同一套分级判据，不重新采一次频谱——
		/// 存下来的必须正好是他刚才用上下键听过的那些条目，多一条少一条都会让人对不上。
		/// 只在有内容时写盘，空列表不生成空文件，避免 TestLogs 里堆一串无用文件。
		/// </summary>
		private void ExportSignalListForKeyboard()
		{
			int count = this._signalListFrequencies.Length;
			if (count <= 0)
			{
				this._accessibilityAnnouncer.Announce("信号列表是空的。按 F8 列出当前信号，或按 F9 扫描波段，再用 Ctrl 加 Shift 加 E 保存", false);
				return;
			}
			DateTime now = DateTime.Now;
			// 程序目录，不是当前工作目录：双击 bat 启动和从快捷方式启动的工作目录不一定相同。
			string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestLogs");
			string prefix = (this._signalListSource == MainForm.SignalListSource.Scan) ? "scan-" : "signals-";
			string path = Path.Combine(directory, prefix + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt");
			try
			{
				System.IO.Directory.CreateDirectory(directory);
				// 带 BOM：这份文件多半会被 Excel 或记事本打开，没有 BOM 时 Excel 会把中文表头认成乱码。
				File.WriteAllText(path, this.BuildSignalListFileText(now), new UTF8Encoding(true));
			}
			catch (Exception ex)
			{
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("EXPORT fail path=" + path + " ex=" + ex.GetType().Name + " msg=" + ex.Message);
				}
				this._accessibilityAnnouncer.Announce("保存失败，写不进 TestLogs 目录", false);
				return;
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("EXPORT ok path=" + path + " count=" + count + " source=" + this._signalListSource + " band=" + this._activeBandIndex + " noise=" + this._signalListNoiseDb.ToString("0.0", CultureInfo.InvariantCulture));
			}
			// 时间念成「14 点 3 分」而不是「14 点 03 分」：读屏对补零的分钟常念成「零三」，听着别扭。
			// 存哪儿只说一次：这是每次都能从 F1 帮助查到的信息，反复念只会拖长每次保存的反馈。
			// 列表已经关掉时数组仍是上一次的快照，这时先点明「上次列表」，免得当成刚扫的结果。
			string where = this.OnceHint("export-path", "，存在程序目录的 TestLogs 里");
			string freshness = this._signalListActive ? string.Empty : "上次列表，";
			this._accessibilityAnnouncer.Announce(freshness + "已保存 " + count + " 条，时间 " + now.Hour + " 点 " + now.Minute + " 分" + where, false);
		}

		/// <summary>
		/// 文件正文：开头一段以井号标注的说明，然后是每条一行、制表符分列。
		/// 用制表符而不是逗号：电台名里迟早会出现逗号，制表符在频率这种纯数字列上不会歧义，
		/// 直接粘进 Excel 也能自动分列。
		/// 频率同时给赫兹原值和人类可读值：前者便于再次导入，后者便于直接读。
		/// </summary>
		private string BuildSignalListFileText(DateTime now)
		{
			StringBuilder builder = new StringBuilder();
			builder.Append("# SDR# 信号记录\r\n");
			// 两个时间都写：数据时间说明这份记录是哪一刻的频谱，导出时间说明文件是哪一刻生成的。
			// 列表关掉后数组还在，隔一阵再导出，两者就会拉开差距，事后看文件也不必猜。
			DateTime taken = (this._signalListSnapshotAt == DateTime.MinValue) ? now : this._signalListSnapshotAt;
			builder.Append("# 数据时间：").Append(taken.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\r\n");
			builder.Append("# 导出时间：").Append(now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\r\n");
			builder.Append("# 来源：").Append((this._signalListSource == MainForm.SignalListSource.Scan) ? "波段扫描" : "实时频谱快照").Append("\r\n");
			if (this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				MainForm.BandPreset preset = MainForm._bandPresets[this._activeBandIndex];
				builder.Append("# 波段：").Append(preset.Name).Append('，')
					.Append(MainForm.FormatFrequencySpanForFile(preset.MinimumFrequency)).Append(" 到 ")
					.Append(MainForm.FormatFrequencySpanForFile(preset.MaximumFrequency)).Append("\r\n");
			}
			builder.Append("# 解调：").Append(this.DescribeDetectorType(this._vfo.DetectorType)).Append("\r\n");
			builder.Append("# 带宽：").Append(MainForm.FormatBandwidth(this.FilterBandwidth)).Append("\r\n");
			// 扫描结果的底噪是逐片各不相同的，同一个分级没有意义，列表里就没留底噪；
			// 这种情况下分级列留空，而不是硬凑一个「底噪」出来。
			if (!float.IsNaN(this._signalListNoiseDb))
			{
				builder.Append("# 底噪：").Append(this._signalListNoiseDb.ToString("0.0", CultureInfo.InvariantCulture)).Append(" 分贝\r\n");
			}
			builder.Append("# 条数：").Append(this._signalListFrequencies.Length).Append("\r\n");
			builder.Append("# 列：频率(赫)\t频率\t强度(分贝)\t分级\r\n");
			for (int i = 0; i < this._signalListFrequencies.Length; i++)
			{
				long frequency = this._signalListFrequencies[i];
				float level = (i < this._signalListLevels.Length) ? this._signalListLevels[i] : float.NaN;
				builder.Append(frequency.ToString(CultureInfo.InvariantCulture)).Append('\t');
				builder.Append(MainForm.FormatFrequencyForFile(frequency)).Append('\t');
				if (!float.IsNaN(level))
				{
					builder.Append(level.ToString("0.0", CultureInfo.InvariantCulture));
				}
				builder.Append('\t');
				string verdict = this.DescribeSignalListLevel(level, this._signalListNoiseDb);
				if (verdict != null)
				{
					builder.Append(verdict);
				}
				builder.Append("\r\n");
			}
			return builder.ToString();
		}

		/// <summary>
		/// 文件里的频率写法，与播报分开：播报念「五百二十六点五 千赫」，文件里写 526.500 千赫。
		/// 小数位固定，不去尾零：15.47880 和 15.37896 摆在一列里才对得齐，
		/// 一眼能看出哪个更高；忽长忽短反而要逐位去数。
		/// 千赫三位是 1 赫精度，兆赫五位是 10 赫精度，单边带和等幅报的几百赫偏移不会丢。
		/// </summary>
		private static string FormatFrequencyForFile(long hertz)
		{
			if (hertz < 1000L)
			{
				return hertz.ToString(CultureInfo.InvariantCulture) + " 赫";
			}
			if (hertz < 1000000L)
			{
				return (hertz / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + " 千赫";
			}
			return (hertz / 1000000.0).ToString("0.00000", CultureInfo.InvariantCulture) + " 兆赫";
		}

		/// <summary>
		/// 波段范围用这个：表头里一行写「15.10000 兆赫 到 15.80000 兆赫」太长，
		/// 范围本身是给人定位用的，去掉多余的零更好念；逐条的频率列仍用固定位数。
		/// </summary>
		private static string FormatFrequencySpanForFile(long hertz)
		{
			if (hertz < 1000L)
			{
				return hertz.ToString(CultureInfo.InvariantCulture) + " 赫";
			}
			bool kilo = hertz < 1000000L;
			string text = kilo
				? (hertz / 1000.0).ToString("0.000", CultureInfo.InvariantCulture)
				: (hertz / 1000000.0).ToString("0.00000", CultureInfo.InvariantCulture);
			if (text.IndexOf('.') >= 0)
			{
				text = text.TrimEnd('0').TrimEnd('.');
			}
			return text + (kilo ? " 千赫" : " 兆赫");
		}
	}
}
