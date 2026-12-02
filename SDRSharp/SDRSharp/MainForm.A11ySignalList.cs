using SDRSharp.Radio;
using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// 信号列表的容量上限。固定值，不随运行时长增长：
		/// 一次 FFT 里真正值得听的峰远不到这个数，封顶是为了让内存占用恒定。
		/// </summary>
		private const int SignalListMaxCount = 50;

		/// <summary>原始峰要多取一些再合并：合并会大幅减少条数，按上限取会漏掉真正的台。</summary>
		private const int SignalListRawPeakFactor = 4;

		/// <summary>
		/// 剔除只占一个点位的孤立尖峰。真电台在本机频谱上至少横跨三个点位
		/// （中波九千赫约四点七个点位），而开关电源谐波、单点噪声毛刺只占一个。
		/// 判据是左右两侧都比峰低至少 SpikeDropDb 分贝；任一侧有肩部就保留，
		/// 宁可多留一条可疑项，也不误删一个弱台。
		/// </summary>
		private static readonly bool RejectIsolatedSpike = Utils.GetBooleanSetting("A11y.RejectIsolatedSpike", true);

		/// <summary>孤立尖峰的陡度门限（分贝）。默认 9，只在 RejectIsolatedSpike 开启时生效。</summary>
		// 默认 9：八位量化的单点位噪声抖动本身就有三到五分贝，六分贝挡不住这类毛刺。
		// 只查左右各一个点位，真实窄带载波的裙边降不到这个数，不会误删。
		private static readonly int SpikeDropDb = Utils.GetIntSetting("A11y.SpikeDropDb", 9);

		/// <summary>
		/// 直流尖峰的排除半径（点位）。零表示关闭。
		/// 直接采样时 ADC 偏置正好压在频谱中心，那是一根固定峰而不是台；
		/// 扫描每换一片就换一次中心，它每片都冒出来一次、频率还次次不同，
		/// 是最容易被当成新台收进列表的一类假信号。按点位算而不是按赫兹算，
		/// 换采样率或换点数都不用跟着调。
		/// </summary>
		private static readonly int DcSpikeBins = Utils.GetIntSetting("A11y.DcSpikeBins", 3);

		private int _signalRejectedCount;
		private string _signalRejectedSample = string.Empty;
		/// <summary>落在直流排除半径里被丢掉的条数，与尖峰剔除分开计，日志里各自成字段。</summary>
		private int _signalRejectedDcCount;

		private bool _signalListActive;
		private int _signalListCursor;

		// 下面四项全部是快照，不是实时值。
		// 之所以坚持快照：频谱每 20 毫秒换一帧，若描述时实时取值，
		// 同一条目会在"进列表时念 30 分贝、回头再看念 16 分贝"，盲人无法判断哪个是真的。
		private long[] _signalListFrequencies = new long[0];
		private float[] _signalListLevels = new float[0];
		private float _signalListNoiseDb = float.NaN;
		private long _signalListCenterFrequency;
		private int _signalListBinCount;
		/// <summary>有没有抓过至少一次。空列表本身也是一次有效快照，新鲜度看这个标志，不看条数。</summary>
		private bool _signalListSnapshotMade;
		/// <summary>
		/// 快照的采集时刻，与「写文件的时刻」分开记。
		/// 列表关掉之后数组还留着，用户过一阵再按保存，写进去的是旧数据；
		/// 表头要是只写导出时间，事后就没法判断这份记录有多旧。
		/// </summary>
		private DateTime _signalListSnapshotAt;

		/// <summary>信号列表的数据来源。Live 会跟着频率变化自动重扫；Scan 不会——
		/// 扫描结果是整段波段的沉淀，不该因为调了下频率就作废。</summary>
		private enum SignalListSource
		{
			Live,
			Scan
		}

		private SignalListSource _signalListSource;

		/// <summary>
		/// 当前的排序方式。默认按强度，与扫描结果、启动播报里的“最强的是”同一口径；
		/// 按频率只改显示顺序，不改扫描结果本身。
		/// </summary>
		private SignalListSort _signalListSort = MainForm.SignalListSort.Strength;

		private enum SignalListSort
		{
			Strength,
			Frequency
		}

		/// <summary>
		/// F8：在当前显示带宽内列出高于底噪的信号，用上下键在信号之间跳。
		/// 与 F6 频谱区、F7 瀑布区互斥——三个读屏区会抢同一批方向键。
		/// </summary>
		private void ToggleSignalList()
		{
			if (this._scanActive)
			{
				this._accessibilityAnnouncer.Announce("扫描进行中，请先按 Escape 或 F9 结束扫描", false);
				return;
			}
			// 巡听试听阶段频率还在自己走：这时建列表，下一次按空格只会念「频率已变化，列表已失效」，
			// Escape 也会先退列表、巡听还在跑。与扫描同样处理，先让用户停巡听。
			if (this._tourListening)
			{
				this._accessibilityAnnouncer.Announce("巡听进行中，请先按 F9 或 Escape 结束巡听", false);
				return;
			}
			if (this._signalListActive)
			{
				this.ExitSignalList();
				return;
			}
			if (this.spectrumAnalyzer == null || this.spectrumAnalyzer.SpectrumBinCount <= 0)
			{
				this._accessibilityAnnouncer.Announce("频谱数据还没准备好，请稍后再试", false);
				return;
			}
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
			if (!this.RefreshSignalList())
			{
				return;
			}
			this._signalListSource = MainForm.SignalListSource.Live;
			this._signalListActive = true;
			this._signalListCursor = 0;
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("信号列表，共 ").Append(this._signalListFrequencies.Length).Append(" 个");
			if (this._signalListFrequencies.Length > 0)
			{
				stringBuilder.Append("，最强的是 ").Append(this.DescribeSignalListEntry(0));
			}
			// 空列表不消耗那条一次性提示：提示要留给真扫到东西的那一次。
			// 长版只讲浏览和 F1，R / L / 导出由 F1 的完整键位表负责，不在这里重复。
			if (this._signalListFrequencies.Length > 0)
			{
				stringBuilder.Append(this.OnceHint("signal-list", "。上下键浏览，Home 和 End 到两端，空格调到此处，F1 听快捷键，Escape 退出"));
			}
			else
			{
				stringBuilder.Append("。上下键浏览，Escape 退出");
			}
			this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
		}

		/// <summary>
		/// 抓一次信号快照。只在按 F8 或 R 时调用，绝不挂定时器：
		/// 频谱每 20 毫秒推一帧，列表若跟着跳动，盲人连一条都读不完。
		/// </summary>
		private bool RefreshSignalList()
		{
			if (!this.CollectSignalsAboveNoise(out this._signalListFrequencies, out this._signalListLevels))
			{
				this._accessibilityAnnouncer.Announce("频谱数据还没准备好，请稍后再试", false);
				return false;
			}
			this._signalListNoiseDb = this.spectrumAnalyzer.GetNoiseFloorInDb();
			this._signalListCenterFrequency = this.spectrumAnalyzer.CenterFrequency;
			this._signalListBinCount = this.spectrumAnalyzer.SpectrumBinCount;
			this._signalListSnapshotMade = true;
			this._signalListSnapshotAt = DateTime.Now;
			if (this._signalListCursor >= this._signalListFrequencies.Length)
			{
				this._signalListCursor = this._signalListFrequencies.Length - 1;
			}
			if (this._signalListCursor < 0)
			{
				this._signalListCursor = 0;
			}
			// 重扫后必须按当前排序重新排一遍，否则用户停在“按频率”上，
			// 按一次 R 就悄悄变回强度序，而播报里还说在按频率。
			this.ApplySignalListSort();
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SIGNAL LIST refresh count=" + this._signalListFrequencies.Length + " cursor=" + this._signalListCursor + " bins=" + this._signalListBinCount + " center=" + this._signalListCenterFrequency + " merge=" + this.ResolveSignalMergeWidth() + " band=" + this._activeBandIndex + " rejected=" + this._signalRejectedCount + " rej=" + this._signalRejectedSample);
			}
			return true;
		}

		/// <summary>
		/// 列表去重粒度：取半个信道带宽，并以三个点位作为下限。
		/// 基准是解调滤波器带宽（中波 8 点 8 千赫、调频 180 千赫），不是频谱显示带宽——
		/// 显示带宽在中波接近两兆，减半就是九百多千赫，整个波段会被并成一两条。
		/// 三点位下限保证 SSB、CW 这类窄带模式不会把一个峰拆成好几条。
		/// 去重宽度与播报精度无关，改精度不会让列表条目数抖动。
		/// </summary>
		private long ResolveSignalMergeWidth()
		{
			long bins = (long)this.spectrumAnalyzer.SpectrumBinCount;
			if (bins < 1L)
			{
				bins = 1L;
			}
			long floor = ((long)this.spectrumAnalyzer.DisplayedBandwidth / bins) * 3L;
			long num = (long)this.FilterBandwidth / 2L;
			if (num < floor)
			{
				num = floor;
			}
			if (num < 1000L)
			{
				num = 1000L;
			}
			return num;
		}

		/// <summary>
		/// 合并后的信号清单。三处播报共用这一份口径——启动、频谱区入口、信号列表。
		/// 各算各的会念出「启动说有 12 个、按 F8 只有 4 个」这种自相矛盾。
		/// </summary>
		private bool CollectSignalsAboveNoise(out long[] frequencies, out float[] levels)
		{
			frequencies = new long[0];
			levels = new float[0];
			if (this.spectrumAnalyzer == null || this.spectrumAnalyzer.SpectrumBinCount <= 0)
			{
				return false;
			}
			// 控件自带的合并宽度是固定的 4 个点位（本机约 8 千赫），对 200 千赫宽的
			// WFM 台远远不够，一个台会裂成七八条裙边峰。
			int[] raw = this.spectrumAnalyzer.GetSignalsAboveNoise(MainForm.WeakSignalDb, MainForm.SignalListMaxCount * MainForm.SignalListRawPeakFactor);
			List<long> collectedFrequencies = new List<long>();
			List<float> collectedLevels = new List<float>();
			// 只在“当前收听频率确实落在某个波段内”时把结果钳到该波段。
			// 中波下限以下那段属于长波，国内基本收不到，留着只会让列表冒出
			// “331 千赫”这种和“中波广播”自相矛盾的条目。
			// 手调到两个波段之间的空隙时不钳，照旧反映整屏频谱。
			long bandMin = 0L;
			long bandMax = 0L;
			bool limitToBand = false;
			if (this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				MainForm.BandPreset preset = MainForm._bandPresets[this._activeBandIndex];
				long current = this.Frequency;
				if (current >= preset.MinimumFrequency && current <= preset.MaximumFrequency)
				{
					bandMin = preset.MinimumFrequency;
					bandMax = preset.MaximumFrequency;
					limitToBand = true;
				}
			}
			Dictionary<string, int> seen = new Dictionary<string, int>();
			int rejectedSpikes = 0;
			StringBuilder rejectedSample = new StringBuilder();
			// 排除半径按点位折算成赫兹：显示带宽除以点数就是每个点位的宽度。
			long centerFrequency = this.spectrumAnalyzer.CenterFrequency;
			int binCount = this.spectrumAnalyzer.SpectrumBinCount;
			double binWidth = (binCount > 0) ? ((double)this.spectrumAnalyzer.DisplayedBandwidth / (double)binCount) : 0.0;
			int rejectedDc = 0;
			for (int i = 0; i < raw.Length; i++)
			{
				if (collectedFrequencies.Count >= MainForm.SignalListMaxCount)
				{
					break;
				}
				long frequency = this.spectrumAnalyzer.GetFrequencyAtBin(raw[i]);
				if (frequency <= 0L)
				{
					continue;
				}
				if (limitToBand && (frequency < bandMin || frequency > bandMax))
				{
					continue;
				}
				float level = this.spectrumAnalyzer.GetLevelInDb(raw[i]);
				// 位置判据先于形状判据：离中心太近的根本不用再看它长什么样。
				if (MainForm.DcSpikeBins > 0 && binWidth > 0.0)
				{
					double offset = Math.Abs((double)(frequency - centerFrequency));
					if (offset < binWidth * (double)MainForm.DcSpikeBins)
					{
						rejectedDc++;
						continue;
					}
				}
				// 峰宽判据：左右两个相邻点位都比峰低 SpikeDropDb 以上，说明这是单点位尖峰。
				// 只删“两侧同时陡降”的，任一侧有肩部一律保留——真台的裙边不会两侧对称塌陷。
				if (MainForm.RejectIsolatedSpike)
				{
					float leftLevel = this.spectrumAnalyzer.GetLevelInDb(raw[i] - 1);
					float rightLevel = this.spectrumAnalyzer.GetLevelInDb(raw[i] + 1);
					if (!float.IsNaN(level) && !float.IsNaN(leftLevel) && !float.IsNaN(rightLevel) && level - leftLevel >= (float)MainForm.SpikeDropDb && level - rightLevel >= (float)MainForm.SpikeDropDb)
					{
						rejectedSpikes++;
						if (rejectedSpikes <= 10)
						{
							if (rejectedSample.Length > 0)
							{
								rejectedSample.Append(',');
							}
							rejectedSample.Append(frequency).Append(':').Append(level.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
						}
						continue;
					}
				}
				// 以“念出来是什么”为去重判据：两条频率若格式化后一字不差，
				// 盲人听到的就是同一条。合并后保留更响的那一条。
				string key = this._accessibilityAnnouncer.FormatFrequencyAt(frequency, this.ResolveSignalMergeWidth());
				int existing;
				if (seen.TryGetValue(key, out existing))
				{
					if (!float.IsNaN(level) && (float.IsNaN(collectedLevels[existing]) || level > collectedLevels[existing]))
					{
						collectedFrequencies[existing] = frequency;
						collectedLevels[existing] = level;
					}
					continue;
				}
				seen[key] = collectedFrequencies.Count;
				collectedFrequencies.Add(frequency);
				collectedLevels.Add(level);
			}
			frequencies = collectedFrequencies.ToArray();
			levels = collectedLevels.ToArray();
			this._signalRejectedCount = rejectedSpikes;
			this._signalRejectedSample = rejectedSample.ToString();
			this._signalRejectedDcCount = rejectedDc;
			return true;
		}

		/// <summary>只要合并后的数量，供启动与频谱区入口播报用，与列表口径一致。</summary>
		private int CountMergedSignalsAboveNoise()
		{
			long[] frequencies;
			float[] levels;
			if (!this.CollectSignalsAboveNoise(out frequencies, out levels))
			{
				return 0;
			}
			return frequencies.Length;
		}

		/// <summary>
		/// 快照与中心频率、点位数量绑定。外部改了频率或带宽之后，旧快照换算出来的
		/// 频率全是错的，会把人调到别处去，所以必须重抓。
		/// 返回 true 表示这次发生了重抓，调用方需要告知用户列表已变。
		/// </summary>
		private bool EnsureSignalListFresh()
		{
			if (this.spectrumAnalyzer == null)
			{
				return false;
			}
			if (this._signalListSource == MainForm.SignalListSource.Scan)
			{
				// 扫描结果是整段波段的沉淀，跟着调谐频率重扫会让它退化成“当前这一片”。
				return false;
			}
			// 空列表也是一次有效快照：“这个范围没有信号”本身就是结论。
			// 按条数判断会让空列表每次按键都重扫一遍，还念“频率已变化”，其实没变。
			if (!this._signalListSnapshotMade)
			{
				return false;
			}
			if (this.spectrumAnalyzer.CenterFrequency == this._signalListCenterFrequency
				&& this.spectrumAnalyzer.SpectrumBinCount == this._signalListBinCount)
			{
				return false;
			}
			if (!this.RefreshSignalList())
			{
				return false;
			}
			this._signalListCursor = 0;
			return true;
		}

		/// <summary>一条信号的念法：频率，强度分级，分贝。全部取自快照。</summary>
		private string DescribeSignalListEntry(int index)
		{
			if (index < 0 || index >= this._signalListFrequencies.Length)
			{
				return string.Empty;
			}
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append(this._accessibilityAnnouncer.FormatFrequency(this._signalListFrequencies[index]));
			float level = (index < this._signalListLevels.Length) ? this._signalListLevels[index] : float.NaN;
			if (!float.IsNaN(level))
			{
				// 扫描来源存的是「高于底噪多少」，每条自带基准，不能再减一次底噪；
				// 实时快照来源存的仍是绝对读数，得减快照里那份底噪。两者不能混用同一个函数。
				string verdict = (this._signalListSource == MainForm.SignalListSource.Scan)
					? this.DescribeDeltaLevel(level)
					: this.DescribeSignalListLevel(level, this._signalListNoiseDb);
				if (verdict != null)
				{
					stringBuilder.Append('，').Append(verdict);
				}
				// 这个列表混着两种来源，分贝的含义也不同：
				// 扫描来源存的就是「高出底噪多少」，实时快照来源存的是绝对读数。
				// 不标出来，同一句话在两份列表里指两件事。
				if (this._signalListSource == MainForm.SignalListSource.Scan)
				{
					stringBuilder.Append('，').Append("高出底噪 ").Append(MainForm.FormatDecibels(level));
				}
				else
				{
					stringBuilder.Append('，').Append("读数 ").Append(MainForm.FormatDecibels(level));
					if (!float.IsNaN(this._signalListNoiseDb) && level - this._signalListNoiseDb > 0f)
					{
						stringBuilder.Append('，').Append("高出底噪 ").Append(MainForm.FormatDecibels(level - this._signalListNoiseDb));
					}
				}
			}
			return stringBuilder.ToString();
		}

		/// <summary>
		/// 与 DescribeLevel 同一套分级判据，区别只在底噪也用快照值：
		/// DescribeLevel 内部实时读底噪，会让同一条目前后念出不同分级。
		/// </summary>
		private string DescribeSignalListLevel(float levelDb, float noiseDb)
		{
			if (float.IsNaN(levelDb) || float.IsNaN(noiseDb))
			{
				return null;
			}
			float difference = levelDb - noiseDb;
			if (difference >= MainForm.StrongSignalDb)
			{
				return "强信号";
			}
			if (difference >= MainForm.WeakSignalDb)
			{
				return "信号";
			}
			return "底噪";
		}

		private string BuildSignalListCursorText()
		{
			return "第 " + (this._signalListCursor + 1) + " 个，共 " + this._signalListFrequencies.Length + " 个，" + this.DescribeSignalListEntry(this._signalListCursor);
		}

		private void MoveSignalListCursor(int direction)
		{
			bool refreshed = this.EnsureSignalListFresh();
			if (this._signalListFrequencies.Length == 0)
			{
				if (refreshed)
				{
					this._accessibilityAnnouncer.Announce("频率已变化，已重新扫描，当前范围内没有明显信号", false);
				}
				else
				{
					this._accessibilityAnnouncer.Announce("列表里没有信号，可以调整频率或带宽后按 R 刷新", false);
				}
				return;
			}
			if (refreshed)
			{
				// 重扫后序号已归零，此时再移动会跳过第 1 个，所以先停在新的第 1 个上。
				this._accessibilityAnnouncer.Announce("频率已变化，列表已重新扫描，" + this.BuildSignalListCursorText(), false);
				return;
			}
			int cursor = this._signalListCursor + direction;
			if (cursor < 0)
			{
				// 到头不循环：循环会让“第 1 个”和“第 9 个”听起来一样，盲人分不清走到哪一端。
				this._signalListCursor = 0;
				this._accessibilityAnnouncer.Announce("已到列表开头，第 1 个，共 " + this._signalListFrequencies.Length + " 个，" + this.DescribeSignalListEntry(0), false);
				return;
			}
			if (cursor >= this._signalListFrequencies.Length)
			{
				int last = this._signalListFrequencies.Length - 1;
				this._signalListCursor = last;
				this._accessibilityAnnouncer.Announce("已到列表末尾，第 " + this._signalListFrequencies.Length + " 个，共 " + this._signalListFrequencies.Length + " 个，" + this.DescribeSignalListEntry(last), false);
				return;
			}
			this._signalListCursor = cursor;
			this.AnnounceSignalListCursor(MainForm.SpectrumKeyDelayMs);
		}

		private void JumpSignalListEdge(bool toLast)
		{
			bool refreshed = this.EnsureSignalListFresh();
			if (this._signalListFrequencies.Length == 0)
			{
				this._accessibilityAnnouncer.Announce(refreshed ? "频率已变化，已重新扫描，当前范围内没有明显信号" : "列表里没有信号", false);
				return;
			}
			this._signalListCursor = toLast ? (this._signalListFrequencies.Length - 1) : 0;
			if (refreshed)
			{
				// 重扫后条数可能变了（刚才 4 个、现在 6 个），不说一声等于凭空换了一份列表。
				this._accessibilityAnnouncer.Announce("频率已变化，列表已重新扫描，" + this.BuildSignalListCursorText(), false);
				return;
			}
			this.AnnounceSignalListCursor(0);
		}

		private void AnnounceSignalListCursor(int delayMs)
		{
			if (this._signalListFrequencies.Length == 0)
			{
				return;
			}
			string text = this.BuildSignalListCursorText();
			if (delayMs > 0)
			{
				// 方向键延后送出，避开读屏软件对方向键的即时处理把语音掐断，与 F6 一致。
				this._accessibilityAnnouncer.AnnounceDelayed(text, delayMs);
			}
			else
			{
				this._accessibilityAnnouncer.Announce(text, false);
			}
		}

		private void TuneToSignalListCursor()
		{
			this.EnsureSignalListFresh();
			if (this._signalListFrequencies.Length == 0)
			{
				this._accessibilityAnnouncer.Announce("列表里没有信号", false);
				return;
			}
			long frequency = this._signalListFrequencies[this._signalListCursor];
			if (frequency <= 0L)
			{
				this._accessibilityAnnouncer.Announce("这个点位换算不出频率，请按 R 刷新后再试", false);
				return;
			}
			// 走频率直达那条已经验证过的通路：抑制波段约束、回读校验、波段与模式跟随、
			// 播报内容与实际应用的是同一份数据。这里不再自己拼一遍。
			long before = this.Frequency;
			long minimum;
			long maximum;
			this.GetTunableFrequencyRange(out minimum, out maximum);
			this.ApplyFrequencyInput(frequency, before, minimum, maximum, null);
		}

		private void RefreshSignalListByKey()
		{
			if (!this.RefreshSignalList())
			{
				return;
			}
			this._signalListCursor = 0;
			if (this._signalListFrequencies.Length == 0)
			{
				this._accessibilityAnnouncer.Announce("已刷新，当前范围内没有明显信号", false);
				return;
			}
			string firstWord = (this._signalListSort == MainForm.SignalListSort.Frequency) ? "最低的是 " : "最强的是 ";
			this._accessibilityAnnouncer.Announce("已刷新，共 " + this._signalListFrequencies.Length + " 个信号，" + firstWord + this.DescribeSignalListEntry(0), false);
		}

		/// <summary>
		/// L：在“按强度”和“按频率”之间切换。只重排显示顺序，不动扫描结果。
		/// 切换后游标回到第 1 个——序号和条目必须一起换，否则人还停在旧序号上，
		/// 听见的却是另一个台。退出列表复位成按强度，下次进来不用记上次怎么排的。
		/// </summary>
		private void ToggleSignalListSort()
		{
			bool refreshed = this.EnsureSignalListFresh();
			if (this._signalListFrequencies.Length == 0)
			{
				this._accessibilityAnnouncer.Announce(refreshed ? "频率已变化，已重新扫描，当前范围内没有明显信号" : "列表里没有信号，可以调整频率或带宽后按 R 刷新", false);
				return;
			}
			this._signalListSort = (this._signalListSort == MainForm.SignalListSort.Strength) ? MainForm.SignalListSort.Frequency : MainForm.SignalListSort.Strength;
			this.ApplySignalListSort();
			this._signalListCursor = 0;
			// 排序在耳朵上只有一句“已按什么排序”，事后无法判断数组到底排没排、
			// 排的是哪一种序，所以把序、条数和第一条的频率与电平一起记下来。
			this._accessibilityAnnouncer.Diag("SIGNAL LIST sort=" + ((this._signalListSort == MainForm.SignalListSort.Frequency) ? "frequency" : "strength") + " count=" + this._signalListFrequencies.Length + " cursor=" + this._signalListCursor + " first=" + ((this._signalListFrequencies.Length > 0) ? this._signalListFrequencies[0] : 0L) + " level=" + ((this._signalListLevels.Length > 0) ? this._signalListLevels[0] : float.NaN));
			string order = (this._signalListSort == MainForm.SignalListSort.Frequency) ? "已按频率排序，从低到高" : "已按强度排序，从强到弱";
			if (refreshed)
			{
				this._accessibilityAnnouncer.Announce("频率已变化，列表已重新扫描，" + order + "，" + this.BuildSignalListCursorText(), false);
				return;
			}
			this._accessibilityAnnouncer.Announce(order + "，" + this.BuildSignalListCursorText(), false);
		}

		/// <summary>
		/// 按当前排序方式重排快照。两种顺序都要能排，不能只排一种：
		/// 从按频率切回按强度时，数组已经是频率序，不重排就等于播报在说谎。
		/// 一律重新分配两个数组，不在原地交换——描述与调谐随时在读它们，
		/// 原地逐对换会让某次按键读到半新半旧的组合。
		/// </summary>
		private void ApplySignalListSort()
		{
			int count = this._signalListFrequencies.Length;
			if (count < 2 || this._signalListLevels.Length != count)
			{
				return;
			}
			bool byFrequency = (this._signalListSort == MainForm.SignalListSort.Frequency);
			int[] order = new int[count];
			for (int i = 0; i < count; i++)
			{
				order[i] = i;
			}
			Array.Sort(order, delegate(int a, int b)
			{
				int result;
				if (byFrequency)
				{
					result = this._signalListFrequencies[a].CompareTo(this._signalListFrequencies[b]);
				}
				else
				{
					float left = this._signalListLevels[a];
					float right = this._signalListLevels[b];
					bool leftInvalid = float.IsNaN(left);
					bool rightInvalid = float.IsNaN(right);
					if (leftInvalid || rightInvalid)
					{
						// 读不到电平的排最后：它连“谁更响”都无从比较。
						result = leftInvalid.CompareTo(rightInvalid);
					}
					else
					{
						result = right.CompareTo(left);
					}
				}
				// 同值按原序号收尾：排序必须可重复，同一次快照排两遍结果要一样。
				return (result != 0) ? result : a.CompareTo(b);
			});
			long[] frequencies = new long[count];
			float[] levels = new float[count];
			for (int i = 0; i < count; i++)
			{
				frequencies[i] = this._signalListFrequencies[order[i]];
				levels[i] = this._signalListLevels[order[i]];
			}
			this._signalListFrequencies = frequencies;
			this._signalListLevels = levels;
		}

		private void ExitSignalList(bool announce = true)
		{
			if (!this._signalListActive)
			{
				return;
			}
			this._signalListActive = false;
			// 快照留着：全扫一次两百秒，扫完关掉列表再导出是真实用法。
			// 这个方法还被「按 F5 或 F10 切到别的列表」调用，那条路径清空等于把结果一起带走；
			// 列表本来就是一次性快照，下一次 F8 或 R 自己会覆盖，不存在「以为它还跟着频谱走」。
			// 来源、采样时刻、排序都不复位：导出要用它们写表头，复位之后文件名会从「扫描」
			// 变成「信号」、列头从「高出底噪」变成「读数」、排序说明也会跟行序对不上。
			this._signalListCursor = 0;
			if (announce)
			{
				// 只给主动退出（Escape）的那条路念：被 F5／F10 顶掉时念了会和下一句挤在一起。
				this._accessibilityAnnouncer.Announce("已退出信号列表，结果还在，Ctrl 加 Shift 加 E 可以导出", false);
			}
		}
	}
}
