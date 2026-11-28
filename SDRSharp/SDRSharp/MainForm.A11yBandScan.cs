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
		/// 每片等待的定时器节拍数。频谱 20 毫秒一帧，12 拍约 240 毫秒。
		/// 60 毫秒不够：调谐后底噪估计要滑动几帧才收敛，早了只认得出强台，
		/// 单次扫描会漏掉一半弱台（实测中波首轮 5 个、次轮 12 个）。
		/// 代价是调频十三片从 0.8 秒变成 3 秒出头，主动扫描可以接受。
		/// </summary>
		private const int ScanTicksPerTile = 12;

		/// <summary>
		/// 扫描开始前的预热拍数，约 2 秒。换频段后自动增益要好几秒才收敛，
		/// 底噪估计没稳定时只认得出强台：实测中波冷启动只找到 5 个，
		/// 连着扫到第四轮才稳定在 14 个，同一频率的电平从 6.7 一路爬到 8.4 分贝。
		/// 把这段收敛期让出去，单次扫描就能给出接近完整的结果。
		/// </summary>
		private const int ScanWarmupTicks = 100;

		/// <summary>
		/// 多片波段的预热拍数，约 0.5 秒。预热是为了等自动增益收敛，
		/// 但真正需要它的是“整段只有一屏”的波段（中波就是这样，每一片都是冷启动）；
		/// 调频十三片，第一片之后每片本身都在等，再开场等两秒纯属拖时间。
		/// </summary>
		private const int ScanWarmupTicksShort = 25;

		/// <summary>
		/// 单片内连采的帧数，以及每几拍采一帧。三帧、每四拍一采，
		/// 十二拍的等待里正好落在第八拍、第四拍和最后一拍。
		/// </summary>
		private const int ScanSampleCount = 3;
		private const int ScanSampleStride = 4;

		/// <summary>片宽占显示带宽的比例。留 15% 重叠，避免滤波器滚降的边缘把信号吃掉。</summary>
		private const double ScanTileWidthRatio = 0.85;

		/// <summary>扫描结果的容量上限。跨一个波段可能上百个峰，封顶让内存占用恒定。</summary>
		private const int ScanResultLimit = 200;

		/// <summary>循环扫描每轮之间的停顿（毫秒），刚好够念一句轮次播报。</summary>
		private const int ScanLoopPauseMs = 2000;

		private bool _scanActive;
		private bool _scanLoop;
		private System.Windows.Forms.Timer _scanTimer;
		private int _scanBandIndex;
		private long _scanBandMin;
		private long _scanBandMax;
		private long _scanTileWidth;
		private int _scanTileIndex;
		private int _scanTileCount;
		private int _scanWaitTicks;
		private int _scanRound;
		private long _scanOriginFrequency;
		private long _scanOriginCenter;
		/// <summary>上一拍我们自己设定的 VFO 频率，用来发现用户中途插手。</summary>
		private long _scanLastAppliedFrequency;
		private bool _scanOriginMuted;
		/// <summary>预热与轮间停顿期间为假。那两段时间频谱还没稳定，采进去只会污染结果。</summary>
		private bool _scanSampling;
		private readonly List<long[]> _scanSampleFrequencies = new List<long[]>();
		private readonly List<float[]> _scanSampleLevels = new List<float[]>();
		private readonly List<long> _scanFoundFrequencies = new List<long>();
		private readonly List<float> _scanFoundLevels = new List<float>();

		/// <summary>
		/// F9：在当前波段内逐片扫描，结果并入信号列表。Ctrl+F9 是循环扫描。
		/// 全程硬钳制在波段内，绝不跨波段——跨边界会让 ActivateBandForCurrentFrequency
		/// 级联改写模式、带宽和参数快照归属，循环扫描每轮都引爆一次，既慢又脏。
		/// </summary>
		private void ToggleBandScan(bool loop)
		{
			if (this._scanActive)
			{
				this.StopBandScan(true, true);
				return;
			}
			if (this._activeBandIndex < 0 || this._activeBandIndex >= MainForm._bandPresets.Length)
			{
				this._accessibilityAnnouncer.Announce("当前没有可扫描的波段", false);
				return;
			}
			if (this.spectrumAnalyzer == null || this.spectrumAnalyzer.SpectrumBinCount <= 0)
			{
				this._accessibilityAnnouncer.Announce("频谱数据还没准备好，请稍后再试", false);
				return;
			}
			if (!this.SourceIsTunable)
			{
				// 声卡、录音文件这类来源不能移动频谱中心，扫描只会在原地打转。
				this._accessibilityAnnouncer.Announce("当前输入源不能调谐，无法扫描", false);
				return;
			}
			MainForm.BandPreset preset = MainForm._bandPresets[this._activeBandIndex];
			if (preset.MaximumFrequency <= preset.MinimumFrequency)
			{
				this._accessibilityAnnouncer.Announce("这个波段的频率范围无效，无法扫描", false);
				return;
			}
			long tileWidth = (long)((double)this.spectrumAnalyzer.DisplayedBandwidth * MainForm.ScanTileWidthRatio);
			if (tileWidth <= 0L)
			{
				this._accessibilityAnnouncer.Announce("显示带宽异常，无法扫描", false);
				return;
			}
			// 三个读屏区都会抢方向键，扫描期间不该有别的东西在跑。
			if (this._signalListActive)
			{
				this.ExitSignalList(false);
			}
			if (this._spectrumReaderActive)
			{
				this.ExitSpectrumReader(false);
			}
			if (this._waterfallReaderActive)
			{
				this.ExitWaterfallReader(false);
			}
			this._scanBandIndex = this._activeBandIndex;
			this._scanBandMin = preset.MinimumFrequency;
			this._scanBandMax = preset.MaximumFrequency;
			this._scanTileWidth = tileWidth;
			this._scanTileCount = (int)((this._scanBandMax - this._scanBandMin + tileWidth - 1L) / tileWidth);
			if (this._scanTileCount < 1)
			{
				this._scanTileCount = 1;
			}
			this._scanLoop = loop;
			this._scanRound = 1;
			this._scanOriginFrequency = this.Frequency;
			this._scanOriginCenter = this.spectrumAnalyzer.CenterFrequency;
			this._scanOriginMuted = this._vfo.Muted;
			this._scanLastAppliedFrequency = this.Frequency;
			this._scanFoundFrequencies.Clear();
			this._scanFoundLevels.Clear();
			this._scanActive = true;
			// 扫描时中心频率一路跳，不静音就是一连串爆音。
			this._vfo.Muted = true;
			this.UpdateMuteButton();
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("开始扫描 ").Append(preset.Name).Append('，');
			// 波段边界必须用精确格式化：播报器的分辨率是 100 千赫，会把 526.5 千赫念成
			// 500 千赫、把 136.975 兆赫念成 137 兆赫。扫描范围照那样念，用户会以为扫的是别的范围。
			stringBuilder.Append(MainForm.FormatFrequencyForBand(this._scanBandMin)).Append(" 到 ").Append(MainForm.FormatFrequencyForBand(this._scanBandMax));
			stringBuilder.Append("，共 ").Append(this._scanTileCount).Append(" 片");
			if (loop)
			{
				stringBuilder.Append("，循环扫描");
			}
			stringBuilder.Append(this.OnceHint("band-scan", "。Escape 停止，F1 听快捷键"));
			this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SCAN start band=" + this._scanBandIndex + " min=" + this._scanBandMin + " max=" + this._scanBandMax + " tileWidth=" + this._scanTileWidth + " tiles=" + this._scanTileCount + " loop=" + (loop ? "1" : "0") + " originCenter=" + this._scanOriginCenter);
			}
			this.BeginScanRound();
		}

		private void BeginScanRound()
		{
			this._scanTileIndex = 0;
			if (!this.MoveScanToCurrentTile())
			{
				this.StopBandScan(false, true);
				this._accessibilityAnnouncer.Announce("无法移动频谱中心，扫描已取消", false);
				return;
			}
			if (this._scanTimer == null)
			{
				// 定时器只在扫描期间存在，StopBandScan 里 Stop + Dispose + 置空。
				// 常驻一个空转的定时器正是“越用越卡”的典型来源。
				this._scanTimer = new System.Windows.Forms.Timer();
				this._scanTimer.Interval = 20;
				this._scanTimer.Tick += this.ScanTimerTick;
			}
			// 启动时等预热，不是等一片：让自动增益先收敛，再采第一片。
			// 多片波段只等半秒，省下的时间够多扫两片。
			this._scanSampling = false;
			this._scanWaitTicks = (this._scanTileCount <= 3) ? MainForm.ScanWarmupTicks : MainForm.ScanWarmupTicksShort;
			this._scanTimer.Start();
		}

		/// <summary>
		/// 把频谱中心和 VFO 一起移到当前片的中点。
		/// 必须显式调 UpdateCenterFrequency：单靠 SetFrequency 只动 VFO，
		/// 频谱窗口纹丝不动，几十片扫下来看的还是同一段 1.9 兆。
		/// centerZoom 传 false，免得每片都重置缩放。
		/// 扫描期间刻意不调 ActivateBandForCurrentFrequency：它内部会 SaveCurrentBandState，
		/// 一轮几十次会把波段的参数快照写花。
		/// </summary>
		private bool MoveScanToCurrentTile()
		{
			long target;
			if (this._scanTileCount <= 1)
			{
				// 一屏就装得下整个波段时，中心对准波段正中，
				// 免得贴边把半个视窗浪费在波段外面。
				target = this._scanBandMin + (this._scanBandMax - this._scanBandMin) / 2L;
			}
			else
			{
				target = this._scanBandMin + (long)this._scanTileIndex * this._scanTileWidth + this._scanTileWidth / 2L;
			}
			if (target > this._scanBandMax)
			{
				target = this._scanBandMax;
			}
			if (target < this._scanBandMin)
			{
				target = this._scanBandMin;
			}
			bool suppressBandConstraint = this._suppressBandConstraint;
			this._suppressBandConstraint = true;
			bool moved;
			try
			{
				moved = this.UpdateCenterFrequency(target, true, false);
			}
			finally
			{
				this._suppressBandConstraint = suppressBandConstraint;
			}
			if (moved)
			{
				// 存实测值而不是 target：调谐范围可能把中心或 VFO 钳一下，
				// 后面要靠等值比较判断用户有没有插手，必须跟设定时读到的一致。
				this._scanLastAppliedFrequency = this.Frequency;
			}
			return moved;
		}

		private void ScanTimerTick(object sender, EventArgs e)
		{
			if (!this._scanActive)
			{
				// 兜底：万一状态被外部直接改掉，也要把定时器停住，不留空转。
				if (this._scanTimer != null)
				{
					this._scanTimer.Stop();
				}
				return;
			}
			// 用户中途按了波段键、调谐键或频率直达就立刻让位。两条判据：
			// 波段归属变了，或者 VFO 不再是上一拍我们自己设的值（覆盖同波段内的手动调谐）。
			if (this._activeBandIndex != this._scanBandIndex || this.Frequency != this._scanLastAppliedFrequency)
			{
				this.AbortBandScanForUserAction();
				return;
			}
			if (this._scanWaitTicks > 0)
			{
				this._scanWaitTicks--;
				if (this._scanSampling)
				{
					if ((this._scanWaitTicks % MainForm.ScanSampleStride) == 0)
					{
						this.CaptureScanSample();
					}
				}
				else if (this._scanWaitTicks == 0)
				{
					// 预热或轮间停顿到此结束：从这一拍开始按片计时，连采三帧。
					this._scanSampling = true;
					this._scanWaitTicks = MainForm.ScanTicksPerTile;
				}
				return;
			}
			this.CollectCurrentTile();
			this._scanTileIndex++;
			if (this._scanTileIndex >= this._scanTileCount)
			{
				this.FinishScanRound();
				return;
			}
			if (!this.MoveScanToCurrentTile())
			{
				this.StopBandScan(true, true);
				return;
			}
			this._scanWaitTicks = MainForm.ScanTicksPerTile;
		}

		/// <summary>
		/// 采当前片：先对本片的三帧做多数票，再把存活的峰并入结果。
		/// 单帧判定的毛病是边缘弱台的读数只要漂零点几分贝就在阈值上下翻面，
		/// 同一段频谱抽样次数越多凑出来的台越多（实测中波单次 9 个、六轮 15 个），
		/// 而这两个数说的是同一件事。三帧里两帧都命中的才算，把这层随机性压掉。
		/// </summary>
		private void CollectCurrentTile()
		{
			int sampleCount = this._scanSampleFrequencies.Count;
			int need = (sampleCount >= MainForm.ScanSampleCount) ? 2 : 1;
			long mergeWidth = this.ResolveSignalMergeWidth();
			List<long> candidateFrequencies = new List<long>();
			List<float> candidateLevels = new List<float>();
			List<int> candidateHits = new List<int>();
			for (int s = 0; s < sampleCount; s++)
			{
				long[] sampleFrequencies = this._scanSampleFrequencies[s];
				float[] sampleLevels = this._scanSampleLevels[s];
				for (int i = 0; i < sampleFrequencies.Length; i++)
				{
					long frequency = sampleFrequencies[i];
					float level = (i < sampleLevels.Length) ? sampleLevels[i] : float.NaN;
					int hit = -1;
					for (int j = 0; j < candidateFrequencies.Count; j++)
					{
						long gap = candidateFrequencies[j] - frequency;
						if (gap < 0L)
						{
							gap = -gap;
						}
						if (gap <= mergeWidth)
						{
							hit = j;
							break;
						}
					}
					if (hit >= 0)
					{
						candidateHits[hit] = candidateHits[hit] + 1;
						if (!float.IsNaN(level) && (float.IsNaN(candidateLevels[hit]) || level > candidateLevels[hit]))
						{
							candidateFrequencies[hit] = frequency;
							candidateLevels[hit] = level;
						}
						continue;
					}
					candidateFrequencies.Add(frequency);
					candidateLevels.Add(level);
					candidateHits.Add(1);
				}
			}
			for (int i = 0; i < candidateFrequencies.Count; i++)
			{
				if (candidateHits[i] >= need)
				{
					this.AddScanResult(candidateFrequencies[i], candidateLevels[i], mergeWidth);
				}
			}
			this._scanSampleFrequencies.Clear();
			this._scanSampleLevels.Clear();
		}

		/// <summary>
		/// 把一条峰并入扫描结果：波段硬钳制、容量封顶、按去重宽度合并。
		/// 去重半径与信号列表同口径——半个信道带宽，下限三个点位。
		/// 同一个台在相邻两片的落点差几个点位，恰好跨过取整边界就变成两条，
		/// 循环扫描时这类边界重复每轮都会多攒一条。
		/// </summary>
		private void AddScanResult(long frequency, float level, long mergeWidth)
		{
			// 硬钳制：越界的点直接丢，绝不交给调谐去“就近处理”。
			if (frequency < this._scanBandMin || frequency > this._scanBandMax)
			{
				return;
			}
			if (this._scanFoundFrequencies.Count >= MainForm.ScanResultLimit)
			{
				return;
			}
			int existing = -1;
			for (int j = 0; j < this._scanFoundFrequencies.Count; j++)
			{
				long gap = this._scanFoundFrequencies[j] - frequency;
				if (gap < 0L)
				{
					gap = -gap;
				}
				if (gap <= mergeWidth)
				{
					existing = j;
					break;
				}
			}
			if (existing >= 0)
			{
				if (!float.IsNaN(level) && (float.IsNaN(this._scanFoundLevels[existing]) || level > this._scanFoundLevels[existing]))
				{
					this._scanFoundFrequencies[existing] = frequency;
					this._scanFoundLevels[existing] = level;
				}
				return;
			}
			this._scanFoundFrequencies.Add(frequency);
			this._scanFoundLevels.Add(level);
		}

		/// <summary>采一帧候选，存进本片的样本表。满三帧就不再采，避免堆上越攒越多。</summary>
		private void CaptureScanSample()
		{
			if (this._scanSampleFrequencies.Count >= MainForm.ScanSampleCount)
			{
				return;
			}
			long[] frequencies;
			float[] levels;
			if (!this.CollectSignalsAboveNoise(out frequencies, out levels))
			{
				return;
			}
			this._scanSampleFrequencies.Add(frequencies);
			this._scanSampleLevels.Add(levels);
		}

		/// <summary>
		/// 把已找到的频率和电平拼成“频率:电平”串，供诊断日志判定重复。
		/// 只打前 24 条，够看清有没有把同一个台拆成多条。
		/// </summary>
		private string DescribeScanResultList()
		{
			StringBuilder stringBuilder = new StringBuilder();
			int show = this._scanFoundFrequencies.Count;
			if (show > 50)
			{
				show = 50;
			}
			for (int i = 0; i < show; i++)
			{
				if (i > 0)
				{
					stringBuilder.Append(',');
				}
				stringBuilder.Append(this._scanFoundFrequencies[i]).Append(':')
					.Append(this._scanFoundLevels[i].ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
			}
			return stringBuilder.ToString();
		}

		private void FinishScanRound()
		{
			if (this._scanLoop)
			{
				int found = this._scanFoundFrequencies.Count;
				this._scanRound++;
				this._scanTileIndex = 0;
				// 轮间停顿不采帧：这两秒频谱停在上一次的片位，采进去会污染下一片。
				this._scanSampling = false;
				this._scanWaitTicks = Math.Max(1, MainForm.ScanLoopPauseMs / 20);
				if (!this.MoveScanToCurrentTile())
				{
					this.StopBandScan(true, true);
					return;
				}
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("SCAN round end round=" + (this._scanRound - 1) + " found=" + found + " rejected=" + this._signalRejectedCount + " rej=" + this._signalRejectedSample + " list=" + this.DescribeScanResultList());
				}
				// 循环时安静得让人以为程序卡了，每轮报一句进度。
				this._accessibilityAnnouncer.Announce("第 " + (this._scanRound - 1) + " 轮，累计 " + found + " 个信号", false);
				return;
			}
			this.StopBandScan(true, true);
		}

		/// <summary>
		/// 停止扫描并释放全部资源。announce 为 true 时把结果并入信号列表并播报。
		/// 无论从哪条路径进来（F9、Escape、波段变化、失败），都必须经过这里，
		/// 否则定时器会留在内存里继续跳频率。
		/// </summary>
		private void StopBandScan(bool announce, bool restorePosition)
		{
			if (!this._scanActive)
			{
				return;
			}
			this._scanActive = false;
			this._scanSampling = false;
			// 片内样本用完即弃，扫描结束不能留一堆数组在堆上。
			this._scanSampleFrequencies.Clear();
			this._scanSampleLevels.Clear();
			if (this._scanTimer != null)
			{
				this._scanTimer.Stop();
				this._scanTimer.Tick -= this.ScanTimerTick;
				this._scanTimer.Dispose();
				this._scanTimer = null;
			}
			this._vfo.Muted = this._scanOriginMuted;
			this.UpdateMuteButton();
			if (restorePosition)
			{
				bool suppressBandConstraint = this._suppressBandConstraint;
				this._suppressBandConstraint = true;
				try
				{
					// 先还原频谱中心（setVFO 传 false，不动 VFO），再还原 VFO。
					if (this._scanOriginCenter > 0L)
					{
						this.UpdateCenterFrequency(this._scanOriginCenter, false, false);
					}
					if (this._scanOriginFrequency > 0L)
					{
						this.SetFrequency(this._scanOriginFrequency, false);
					}
				}
				finally
				{
					this._suppressBandConstraint = suppressBandConstraint;
				}
			}
			int count = this._scanFoundFrequencies.Count;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SCAN stop rounds=" + this._scanRound + " found=" + count + " restoredCenter=" + this._scanOriginCenter + " restoredFreq=" + this._scanOriginFrequency + " actualCenter=" + this.spectrumAnalyzer.CenterFrequency + " actualFreq=" + this.Frequency + " noise=" + this.spectrumAnalyzer.GetNoiseFloorInDb().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ceil=" + this.DescribeScanCeiling().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " rejected=" + this._signalRejectedCount + " list=" + this.DescribeScanResultList());
			}
			if (!announce)
			{
				return;
			}
			if (count == 0)
			{
				this._accessibilityAnnouncer.Announce("扫描结束，这个波段没有发现明显信号", false);
				return;
			}
			this.LoadScanResultsIntoSignalList();
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("扫描结束，共 ").Append(count).Append(" 个信号，最强的是 ").Append(this.DescribeSignalListEntry(0));
			string saturation = this.DescribeScanSaturation();
			if (saturation != null)
			{
				stringBuilder.Append("。").Append(saturation);
			}
			stringBuilder.Append("。上下键浏览，空格调到此处，Escape 退出");
			this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
		}

		/// <summary>
		/// 电平天花板。GetLevelInDb 的算法是 offset 加点位字节乘显示范围再除以 255，
		/// 字节封顶 255，所以读数存在一个固定上限，超过它的信号全被压成同一个数。
		/// </summary>
		private float DescribeScanCeiling()
		{
			return (float)this.spectrumAnalyzer.DisplayOffset + (float)this.spectrumAnalyzer.DisplayRange;
		}

		/// <summary>
		/// 过半条目的电平都撞在天花板上时，提醒降低射频增益。
		/// 盲人看不见瀑布图，增益开过头只会听到一大堆“很强”的信号，
		/// 分不清哪是真台哪是互调产物——这个判断只能由程序替他说出来。
		/// </summary>
		private string DescribeScanSaturation()
		{
			int total = this._scanFoundFrequencies.Count;
			if (total < 3)
			{
				return null;
			}
			float ceiling = this.DescribeScanCeiling();
			int clipped = 0;
			for (int i = 0; i < total; i++)
			{
				float level = this._scanFoundLevels[i];
				if (!float.IsNaN(level) && level >= ceiling - 0.2f)
				{
					clipped++;
				}
			}
			if (clipped * 2 < total)
			{
				return null;
			}
			return "其中 " + clipped + " 个电平已经到顶，建议降低射频增益后重扫";
		}

		/// <summary>
		/// 用户在扫描途中动了波段或频率时调用：只收摊，不还原位置、不播报、不并入列表。
		/// 还原位置会把用户刚输入的频率直接覆盖掉——实测过一次：扫描中按波段键切到海事 VHF，
		/// 停扫后频率被拉回 147.6 兆赫，界面成了「海事 VHF + 147.6 兆赫」这种自相矛盾的组合。
		/// 播报也要忍住：波段切换刚念过一句，这里再念会把它掐断。
		/// </summary>
		private void AbortBandScanForUserAction()
		{
			this._scanActive = false;
			this._scanSampling = false;
			this._scanSampleFrequencies.Clear();
			this._scanSampleLevels.Clear();
			if (this._scanTimer != null)
			{
				this._scanTimer.Stop();
				this._scanTimer.Tick -= this.ScanTimerTick;
				this._scanTimer.Dispose();
				this._scanTimer = null;
			}
			this._vfo.Muted = this._scanOriginMuted;
			this.UpdateMuteButton();
			this._scanFoundFrequencies.Clear();
			this._scanFoundLevels.Clear();
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SCAN abort by user band=" + this._activeBandIndex + " freq=" + this.Frequency);
			}
		}

		/// <summary>
		/// 结果并入信号列表，用户已经会上下键浏览、空格调谐，学习成本为零。
		/// 按强度降序重排：扫描是逐片收集的，原始顺序是空间顺序，不是强度顺序。
		/// </summary>
		private void LoadScanResultsIntoSignalList()
		{
			int count = this._scanFoundFrequencies.Count;
			int[] order = new int[count];
			for (int i = 0; i < count; i++)
			{
				order[i] = i;
			}
			Array.Sort(order, delegate(int a, int b)
			{
				float left = this._scanFoundLevels[a];
				float right = this._scanFoundLevels[b];
				bool leftInvalid = float.IsNaN(left);
				bool rightInvalid = float.IsNaN(right);
				if (leftInvalid && rightInvalid)
				{
					return 0;
				}
				if (leftInvalid)
				{
					return 1;
				}
				if (rightInvalid)
				{
					return -1;
				}
				return right.CompareTo(left);
			});
			long[] frequencies = new long[count];
			float[] levels = new float[count];
			for (int i = 0; i < count; i++)
			{
				frequencies[i] = this._scanFoundFrequencies[order[i]];
				levels[i] = this._scanFoundLevels[order[i]];
			}
			this._signalListFrequencies = frequencies;
			this._signalListLevels = levels;
			// 跨片的底噪各不相同，统一分级没有意义，置 NaN 让播报只念频率和分贝。
			this._signalListNoiseDb = float.NaN;
			this._signalListSnapshotMade = true;
			this._signalListSnapshotAt = DateTime.Now;
			this._signalListCursor = 0;
			this._signalListSource = MainForm.SignalListSource.Scan;
			// 扫描结果刚按强度降序排好，排序状态跟着归位，免得继承上次进列表时的“按频率”。
			this._signalListSort = MainForm.SignalListSort.Strength;
			this._signalListActive = true;
			this._scanFoundFrequencies.Clear();
			this._scanFoundLevels.Clear();
		}
	}
}
