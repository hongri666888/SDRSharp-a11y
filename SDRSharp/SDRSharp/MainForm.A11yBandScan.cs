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

		// ---- 全频段扫描（M37）------------------------------------------------
		// 与 F9 的关系：F9 扫一个波段；全扫按频率升序把波段表走一遍，每段都用该段自己的
		// 原生模式与带宽（判定口径与 F9 段内一致），结果累积进同一个信号列表。
		// 不能"沿用当前模式扫完全部"：去重宽度取的是解调带宽的一半，
		// 用 AM 的六千赫去扫调频段，一个二百千赫宽的台会裂成十几条假信号。

		/// <summary>全扫是否在进行。停止、失败、用户插手三条路径都看它决定还原哪几样。</summary>
		private bool _sweepActive;

		/// <summary>本次要扫的波段序号，按频率升序。整段落在设备范围外的段不入队。</summary>
		private int[] _sweepBands = new int[0];

		/// <summary>当前扫到 _sweepBands 的第几个，也就等于已经扫完的段数。</summary>
		private int _sweepPosition;

		/// <summary>因超出设备范围而未入队的段数。播报里必须说，免得人以为程序私自跳段。</summary>
		private int _sweepSkipped;

		/// <summary>队列里每一段都扫完了。只有它为真，停止播报才说“扫完”，否则说“已停止”。</summary>
		private bool _sweepCompleted;

		private DateTime _sweepStartedAt;

		/// <summary>开扫时的波段归属。全扫会换三十几次段，收摊要把它还回去。</summary>
		private int _sweepOriginBandIndex = -1;

		/// <summary>开扫时的解调模式。用户可能在这个波段里用的是非原生模式，还原不能靠 ApplyBandPreset。</summary>
		private SDRSharp.Radio.DetectorType _sweepOriginDetector;

		/// <summary>开扫时的整份参数快照，与收藏、波段快照同一份长度。</summary>
		private int[] _sweepOriginModeState;

		/// <summary>开扫时的音量。换段会自动恢复该段音量，所以必须单独记一份原值。</summary>
		private int _sweepOriginVolume = -1;

		/// <summary>开扫前的守听状态，-1 表示本来没开、不用恢复。</summary>
		private int _sweepWatchModeBefore = -1;

		/// <summary>开扫前信号监视是否开着。</summary>
		private bool _sweepMeterBefore;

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
			if (this._tourPending)
			{
				// 巡听的扫描阶段。这里只说"先扫一遍"，因为几个信号、每个停多久，
				// 都要扫完才知道，那时由 BeginTourListening 一次说清。
				stringBuilder.Append("开始巡听 ").Append(preset.Name).Append("，先扫一遍，请稍等");
				this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("SCAN start band=" + this._scanBandIndex + " min=" + this._scanBandMin + " max=" + this._scanBandMax + " tileWidth=" + this._scanTileWidth + " tiles=" + this._scanTileCount + " loop=0 tour=1 originCenter=" + this._scanOriginCenter);
				}
				this.BeginScanRound();
				return;
			}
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

		/// <summary>
		/// 裸 S：全频段扫描（M37）。按频率升序把波段表走一遍，每段换成该段自己的原生模式，
		/// 结果累积到同一个信号列表。已经在扫（单段或全扫）时，这个键就是“停”。
		/// </summary>
		private void StartFullBandSweep()
		{
			if (this._scanActive)
			{
				this.StopBandScan(true, true);
				return;
			}
			if (this.spectrumAnalyzer == null || this.spectrumAnalyzer.SpectrumBinCount <= 0)
			{
				this._accessibilityAnnouncer.Announce("频谱数据还没准备好，请稍后再试", false);
				return;
			}
			if (!this.SourceIsTunable)
			{
				this._accessibilityAnnouncer.Announce("当前输入源不能调谐，无法扫描", false);
				return;
			}
			long tileWidth = (long)((double)this.spectrumAnalyzer.DisplayedBandwidth * MainForm.ScanTileWidthRatio);
			if (tileWidth <= 0L)
			{
				this._accessibilityAnnouncer.Announce("显示带宽异常，无法扫描", false);
				return;
			}
			// 录音必须由用户自己停。替他停，回来只会发现文件被腰斩，而且不知道为什么。
			if (this._audioRecorder != null)
			{
				this._accessibilityAnnouncer.Announce("正在录音，请先按 Ctrl 加 R 停止录音，再全频段扫描", false);
				return;
			}
			long tunableMin;
			long tunableMax;
			this.GetTunableFrequencyRange(out tunableMin, out tunableMax);
			List<int> queue = new List<int>();
			int skipped = 0;
			int estimatedSeconds = 0;
			for (int i = 0; i < MainForm._bandPresets.Length; i++)
			{
				MainForm.BandPreset candidate = MainForm._bandPresets[i];
				if (candidate.MaximumFrequency <= candidate.MinimumFrequency)
				{
					skipped++;
					continue;
				}
				// 整段都在设备范围之外才跳过。只越一半的段照扫：越界的那几片会被
				// UpdateCenterFrequency 钳到边界上，扫不出东西，但不会扫错地方。
				if (tunableMax > 0L && candidate.MinimumFrequency > tunableMax)
				{
					skipped++;
					continue;
				}
				if (tunableMin > 0L && candidate.MaximumFrequency < tunableMin)
				{
					skipped++;
					continue;
				}
				queue.Add(i);
				int tiles = (int)((candidate.MaximumFrequency - candidate.MinimumFrequency + tileWidth - 1L) / tileWidth);
				if (tiles < 1)
				{
					tiles = 1;
				}
				int warmup = (tiles <= 3) ? MainForm.ScanWarmupTicks : MainForm.ScanWarmupTicksShort;
				estimatedSeconds += (tiles * MainForm.ScanTicksPerTile + warmup) * 20 / 1000;
			}
			if (queue.Count == 0)
			{
				this._accessibilityAnnouncer.Announce("没有落在设备范围内的波段，无法全频段扫描", false);
				return;
			}
			// 每次换段都要切模式、钳带宽、重启音频链路，按每段一点九秒估。
			// 实测（2026-11-28，片宽 1632000，32 段 112 片）：全程 131.5 秒，
			// 反算每段固定约 3.3 秒（含 2 秒预热）、每片约 0.23 秒。
			// 原先按 0.6 秒估，32 段少报 40 秒（四成），所以这里放到 1.9 秒。
			estimatedSeconds += queue.Count * 19 / 10;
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
			if (this._favoriteListActive)
			{
				this.ExitFavoriteList(false);
			}
			if (this._recordingListActive)
			{
				this.ExitRecordingList(false);
			}
			this._sweepBands = queue.ToArray();
			this._sweepPosition = 0;
			this._sweepSkipped = skipped;
			this._sweepCompleted = false;
			this._sweepStartedAt = DateTime.Now;
			this._sweepOriginBandIndex = this._activeBandIndex;
			this._sweepOriginDetector = this._vfo.DetectorType;
			this._sweepOriginModeState = this.GetModeState();
			this._sweepOriginVolume = (this.audioGainTrackBar != null) ? this.audioGainTrackBar.Value : -1;
			// 守听每秒采一次样，全扫每秒换好几个片，会被它当成“信号出现”喊上百次。
			// 记下状态再静默关掉，扫完原样开回来——不关，语音会被淹没；不记，回来就少了东西。
			this._sweepWatchModeBefore = -1;
			if (this._watchMode != 0)
			{
				this._sweepWatchModeBefore = this._watchMode;
				this._watchMode = 0;
				this._watchTicks = 0;
				this._watchSignalSamples = 0;
				this._watchQuietSamples = 0;
			}
			this._sweepMeterBefore = false;
			if (this._signalMeterActive)
			{
				this._sweepMeterBefore = true;
				this.StopSignalMeter(null);
			}
			this._scanBandIndex = this._sweepBands[0];
			this._scanTileWidth = tileWidth;
			this._scanLoop = false;
			this._scanRound = 1;
			this._scanOriginFrequency = this.Frequency;
			this._scanOriginCenter = this.spectrumAnalyzer.CenterFrequency;
			this._scanOriginMuted = this._vfo.Muted;
			this._scanLastAppliedFrequency = this.Frequency;
			this._scanFoundFrequencies.Clear();
			this._scanFoundLevels.Clear();
			this._scanActive = true;
			this._sweepActive = true;
			// 扫描时中心频率一路跳，不静音就是一连串爆音。
			this._vfo.Muted = true;
			this.UpdateMuteButton();
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("开始全频段扫描，共 ").Append(this._sweepBands.Length).Append(" 段");
			if (skipped > 0)
			{
				stringBuilder.Append("，跳过 ").Append(skipped).Append(" 段，超出设备范围");
			}
			stringBuilder.Append("，").Append(MainForm.DescribeScanDuration(estimatedSeconds));
			stringBuilder.Append(this.OnceHint("band-sweep", "。Escape 停止，F1 听快捷键"));
			this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SCANALL start bands=" + this._sweepBands.Length + " skipped=" + skipped + " tileWidth=" + tileWidth + " est=" + estimatedSeconds + " originBand=" + this._sweepOriginBandIndex + " originFreq=" + this._scanOriginFrequency + " originCenter=" + this._scanOriginCenter + " mode=" + this._sweepOriginDetector.ToString() + " volume=" + this._sweepOriginVolume + " watch=" + this._sweepWatchModeBefore + " meter=" + (this._sweepMeterBefore ? "1" : "0"));
			}
			if (!this.BeginSweepBand())
			{
				this.StopBandScan(true, true);
			}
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
			this.EnsureScanTimer();
			// 启动时等预热，不是等一片：让自动增益先收敛，再采第一片。
			// 多片波段只等半秒，省下的时间够多扫两片。
			this._scanSampling = false;
			this._scanWaitTicks = (this._scanTileCount <= 3) ? MainForm.ScanWarmupTicks : MainForm.ScanWarmupTicksShort;
			this._scanTimer.Start();
		}

		/// <summary>
		/// 定时器只在扫描期间存在，StopBandScan 里 Stop + Dispose + 置空。
		/// 常驻一个空转的定时器正是“越用越卡”的典型来源。
		/// 全扫每换一段也要起一次，所以抽成一处，两处不再各写一遍。
		/// </summary>
		private void EnsureScanTimer()
		{
			if (this._scanTimer != null)
			{
				return;
			}
			this._scanTimer = new System.Windows.Forms.Timer();
			this._scanTimer.Interval = 20;
			this._scanTimer.Tick += this.ScanTimerTick;
		}

		/// <summary>
		/// 开到队列里的下一段：静默应用该段的预设（模式、带宽、音量），重算片数与预热，
		/// 然后交给现有的逐片推进。返回 false 表示队列走完，或者剩下的段一个都开不起来。
		/// </summary>
		private bool BeginSweepBand()
		{
			while (this._sweepPosition < this._sweepBands.Length)
			{
				int bandIndex = this._sweepBands[this._sweepPosition];
				MainForm.BandPreset preset = MainForm._bandPresets[bandIndex];
				this.ApplyBandPreset(bandIndex, true);
				// ApplyBandPreset 在模式切不过去时会回滚波段归属。这种段只能跳过：
				// 让它的频率范围冒充“当前扫的段”，结果会全被钳到别处去。
				if (this._activeBandIndex != bandIndex)
				{
					if (this._accessibilityAnnouncer.DiagEnabled)
					{
						this._accessibilityAnnouncer.Diag("SCANALL band fail idx=" + bandIndex + " active=" + this._activeBandIndex);
					}
					this._sweepPosition++;
					continue;
				}
				this._scanBandIndex = bandIndex;
				this._scanBandMin = preset.MinimumFrequency;
				this._scanBandMax = preset.MaximumFrequency;
				// 片宽每段重算：换模式在部分前端上会改采样率、重启流，显示带宽跟着变。
				// 沿用开扫那一刻的宽度，片会比视窗宽或窄，前者漏扫、后者重复扫。
				long bandTileWidth = (long)((double)this.spectrumAnalyzer.DisplayedBandwidth * MainForm.ScanTileWidthRatio);
				if (bandTileWidth <= 0L)
				{
					bandTileWidth = this._scanTileWidth;
				}
				this._scanTileWidth = bandTileWidth;
				this._scanTileCount = (int)((this._scanBandMax - this._scanBandMin + bandTileWidth - 1L) / bandTileWidth);
				if (this._scanTileCount < 1)
				{
					this._scanTileCount = 1;
				}
				this._scanTileIndex = 0;
				// ApplyBandPreset 只把 VFO 报到段下限，频谱中心还留在上一段。这里先把中心
				// 对齐到同一个频点（setVFO 传 false，不动 VFO）：否则第一片
				// MoveScanToCurrentTile 会把两者各自的旧偏移原样搬过去，VFO 直接被甩到段外，
				// 还要念一句“已超出波段范围”。
				this.UpdateCenterFrequency(this.Frequency, false, false);
				// 定时器判“用户插手”用的是“频率不等于上一拍我们设的值”，这一句必须先更新，
				// 否则换段后的第一个二十毫秒就被当成用户动了手，扫描当场中止。
				this._scanLastAppliedFrequency = this.Frequency;
				if (!this.MoveScanToCurrentTile())
				{
					if (this._accessibilityAnnouncer.DiagEnabled)
					{
						this._accessibilityAnnouncer.Diag("SCANALL band move fail idx=" + bandIndex);
					}
					this._sweepPosition++;
					continue;
				}
				this._scanSampling = false;
				this._scanWaitTicks = (this._scanTileCount <= 3) ? MainForm.ScanWarmupTicks : MainForm.ScanWarmupTicksShort;
				this.EnsureScanTimer();
				this._scanTimer.Start();
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("SCANALL band idx=" + bandIndex + " mode=" + this._vfo.DetectorType.ToString() + " tiles=" + this._scanTileCount + " min=" + this._scanBandMin + " max=" + this._scanBandMax + " accumulated=" + this._scanFoundFrequencies.Count);
				}
				// 每段报一句。八十多秒里一直不吭声，没法判断是慢还是卡死。
				this._accessibilityAnnouncer.Announce("第 " + (this._sweepPosition + 1) + " 段，" + preset.Name, false);
				return true;
			}
			return false;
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
			// 巡听（M39）：扫描这一趟跑完了，接着进试听阶段，不走下面的收摊逻辑。
			// 收摊会还原频率与中心，而巡听正要拿它们当基准；它还会把结果并进列表
			// 并播"上下键浏览"，与巡听的开场撞车。这两件事都由巡听自己按顺序做。
			if (this._tourPending)
			{
				this.BeginTourListening();
				return;
			}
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
			if (this._sweepActive)
			{
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("SCANALL band end idx=" + this._scanBandIndex + " position=" + (this._sweepPosition + 1) + "/" + this._sweepBands.Length + " found=" + this._scanFoundFrequencies.Count + " rejected=" + this._signalRejectedCount);
				}
				this._sweepPosition++;
				// 上一段最后一帧的样本不能带进下一段：换段后频谱内容完全不同，
				// 留着会让下一段的第一片拿旧样本凑多数票。
				this._scanSampleFrequencies.Clear();
				this._scanSampleLevels.Clear();
				if (this.BeginSweepBand())
				{
					return;
				}
				this._sweepCompleted = true;
				this.StopBandScan(true, true);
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
			bool sweep = this._sweepActive;
			this._sweepActive = false;
			this._scanActive = false;
			this._scanSampling = false;
			// 巡听在扫描阶段被外面停掉（Escape、波段变化、扫描失败），会话要一起收。
			// 不收的话 _tourActive 会悬着，下一次按 F9 变成"停止"而不是"开始"。
			// BeginTourListening 与 StopListenTour 都不走这里（它们自己调 AbandonScanStage），
			// 所以这一条不会误清正在进行的巡听。
			if (this._tourActive)
			{
				this.AbortTourState(true);
			}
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
			if (sweep)
			{
				// 全扫换了三十几次段，要还原的东西比单段多四样，顺序也敏感，单独走一条。
				this.RestorePositionAfterSweep(restorePosition);
			}
			else
			{
				this._vfo.Muted = this._scanOriginMuted;
				this.UpdateMuteButton();
			}
			if (!sweep && restorePosition)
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
			// 撞顶提示必须在这里算：LoadScanResultsIntoSignalList 末尾会把 _scanFound* 清空，
			// 之后再算永远是零条，那句提醒从来没有机会出现（1.8.2 之前一直如此）。
			string saturation = (count > 0) ? this.DescribeScanSaturation() : null;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SCAN stop rounds=" + this._scanRound + " found=" + count + " restoredCenter=" + this._scanOriginCenter + " restoredFreq=" + this._scanOriginFrequency + " actualCenter=" + this.spectrumAnalyzer.CenterFrequency + " actualFreq=" + this.Frequency + " noise=" + this.spectrumAnalyzer.GetNoiseFloorInDb().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ceil=" + this.DescribeScanCeiling().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " rejected=" + this._signalRejectedCount + " list=" + this.DescribeScanResultList());
				if (sweep)
				{
					this._accessibilityAnnouncer.Diag("SCANALL stop completed=" + (this._sweepCompleted ? "1" : "0") + " position=" + this._sweepPosition + "/" + this._sweepBands.Length + " found=" + count + " skipped=" + this._sweepSkipped + " elapsed=" + (int)(DateTime.Now - this._sweepStartedAt).TotalSeconds + " band=" + this._activeBandIndex + " freq=" + this.Frequency + " center=" + this.spectrumAnalyzer.CenterFrequency + " mode=" + this._vfo.DetectorType.ToString() + " volume=" + ((this.audioGainTrackBar != null) ? this.audioGainTrackBar.Value : -1) + " muted=" + (this._vfo.Muted ? "1" : "0"));
				}
			}
			if (!announce)
			{
				this.ClearSweepState();
				return;
			}
			if (count == 0)
			{
				this._accessibilityAnnouncer.Announce(sweep ? this.BuildSweepEndText(true, 0) : "扫描结束，这个波段没有发现明显信号", false);
				this.ClearSweepState();
				return;
			}
			this.LoadScanResultsIntoSignalList(sweep);
			StringBuilder stringBuilder = new StringBuilder();
			if (sweep)
			{
				stringBuilder.Append(this.BuildSweepEndText(false, count));
			}
			else
			{
				stringBuilder.Append("扫描结束，共 ").Append(count).Append(" 个信号，最强的是 ").Append(this.DescribeSignalListEntry(0));
			}
			if (saturation != null)
			{
				stringBuilder.Append("。").Append(saturation);
			}
			stringBuilder.Append("。上下键浏览，空格调到此处，Escape 退出");
			this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
			this.ClearSweepState();
		}

		/// <summary>
		/// 全扫结束那句。扫完、提前停、一个也没找到，三种说法必须分开：
		/// 说错一句，人就分不清该按下一次还是换个波段再扫。
		/// </summary>
		private string BuildSweepEndText(bool empty, int count)
		{
			StringBuilder builder = new StringBuilder();
			if (empty)
			{
				builder.Append(this._sweepCompleted
					? "全频段扫描结束，这些波段没有发现明显信号"
					: ("全频段扫描已停止，扫了 " + this._sweepPosition + " 段，没有发现明显信号"));
			}
			else if (this._sweepCompleted)
			{
				builder.Append("全频段扫描结束，共 ").Append(this._sweepBands.Length).Append(" 段，找到 ").Append(count).Append(" 个信号，最低的是 ").Append(this.DescribeSignalListEntry(0));
			}
			else
			{
				builder.Append("全频段扫描已停止，扫了 ").Append(this._sweepPosition).Append(" 段，共 ").Append(this._sweepBands.Length).Append(" 段，找到 ").Append(count).Append(" 个信号");
			}
			if (this._sweepSkipped > 0)
			{
				builder.Append("，跳过 ").Append(this._sweepSkipped).Append(" 段，超出设备范围");
			}
			return builder.ToString();
		}

		/// <summary>
		/// 预计时长说成人话。按片数与预热用同一套常量算，不会报出一个和实际差一倍的值。
		/// 零头向上取到五秒：说“约”时不必精确到秒，也不能说小。
		/// </summary>
		private static string DescribeScanDuration(int seconds)
		{
			if (seconds < 5)
			{
				seconds = 5;
			}
			if (seconds < 60)
			{
				return "预计约 " + ((seconds + 4) / 5 * 5) + " 秒";
			}
			int minutes = seconds / 60;
			int rest = (seconds % 60 + 4) / 5 * 5;
			if (rest >= 60)
			{
				minutes++;
				rest = 0;
			}
			return (rest == 0) ? ("预计约 " + minutes + " 分") : ("预计约 " + minutes + " 分 " + rest + " 秒");
		}

		/// <summary>扫完或中止后把全扫状态清干净。不清会让下一次扫继承上一轮的段数。</summary>
		private void ClearSweepState()
		{
			this._sweepBands = new int[0];
			this._sweepPosition = 0;
			this._sweepSkipped = 0;
			this._sweepCompleted = false;
			this._sweepOriginBandIndex = -1;
			this._sweepOriginModeState = null;
			this._sweepOriginVolume = -1;
			this._sweepWatchModeBefore = -1;
			this._sweepMeterBefore = false;
		}

		/// <summary>
		/// 全扫收摊。要还原七样：波段归属、音量、频谱中心、频率、解调模式、整份参数快照、静音。
		/// 顺序不能变，理由三条：
		/// 一、先把波段归属改回去，音量条的 ValueChanged 才会写进原来那个波段的格子，
		///     否则这一声会被记到最后一个扫过的波段头上；
		/// 二、中心与频率必须在抑制波段约束的前提下还原，否则跨段钳位会把人拉回段下限；
		/// 三、参数快照最后套，否则带宽会被刚离开那一段的边界再钳一次。
		/// </summary>
		private void RestorePositionAfterSweep(bool restorePosition)
		{
			if (restorePosition && this._sweepOriginBandIndex >= 0 && this._sweepOriginBandIndex < MainForm._bandPresets.Length)
			{
				this._activeBandIndex = this._sweepOriginBandIndex;
			}
			if (restorePosition && this.audioGainTrackBar != null
				&& this._sweepOriginVolume >= this.audioGainTrackBar.Minimum
				&& this._sweepOriginVolume <= this.audioGainTrackBar.Maximum)
			{
				// 直接写控件：ValueChanged 里还有静音判定、提示文本和增益下发整条链路。
				this.audioGainTrackBar.Value = this._sweepOriginVolume;
			}
			if (restorePosition)
			{
				bool suppressBandConstraint = this._suppressBandConstraint;
				this._suppressBandConstraint = true;
				try
				{
					if (this._scanOriginCenter > 0L)
					{
						this.UpdateCenterFrequency(this._scanOriginCenter, false, false);
					}
					if (this._scanOriginFrequency > 0L)
					{
						this.SetFrequency(this._scanOriginFrequency, false);
					}
					// 开扫时本来就不在任何波段内（停在两段之间的空隙上）：
					// 按还原后的频率重新认一次归属，认不出就置 -1，
					// 不能让“最后一个扫过的波段”顶在那里，那会出现波段名与频率互相打架。
					if (this._sweepOriginBandIndex < 0)
					{
						this._activeBandIndex = this.FindBandIndexForFrequency(this.Frequency);
					}
				}
				finally
				{
					this._suppressBandConstraint = suppressBandConstraint;
				}
				this.RestoreSweepOriginMode();
			}
			this._vfo.Muted = this._scanOriginMuted;
			this.UpdateMuteButton();
			this.ResumePausedWatchers();
		}

		/// <summary>
		/// 把解调模式和整份参数快照还回去。不能借 ApplyBandPreset：它一律用波段的原生模式，
		/// 而用户离开时用的可能不是原生模式（例如在调频波段里听 AM）。
		/// </summary>
		private void RestoreSweepOriginMode()
		{
			if (this._sweepOriginModeState == null)
			{
				return;
			}
			SDRSharp.Radio.DetectorType target = this._sweepOriginDetector;
			if (this._vfo.DetectorType != target)
			{
				RadioButton button = this.FindModeRadioButton(target);
				if (button != null)
				{
					// 走既有的模式切换通路：解调器、视图带型、音频增益都由它负责。
					// 快照通过这两个字段交进去，切换过程直接用，不去读别的段的格子。
					this._bandStateApplicationIndex = this._sweepOriginBandIndex;
					this._bandStateApplicationState = this._sweepOriginModeState;
					try
					{
						this.SelectModeRadioButton(button);
					}
					finally
					{
						this._bandStateApplicationIndex = -1;
						this._bandStateApplicationState = null;
					}
				}
			}
			bool suppressBandConstraint = this._suppressBandConstraint;
			this._suppressBandConstraint = true;
			try
			{
				// 最后整份套一遍：模式切换通路自己也会套一次，但中间可能被带宽钳位改掉一两项，
				// 而这一份是用户离开时的原值，必须一字不差。
				this.SetModeState(this._sweepOriginModeState);
			}
			finally
			{
				this._suppressBandConstraint = suppressBandConstraint;
			}
		}

		/// <summary>
		/// 把全扫暂停的守听或监视交还回去。两者互斥，最多只有一个原来是开着的。
		/// 静默恢复，不插一句“监视已恢复”：紧接着还要念扫描结果，两句挤在一起只会互相打断。
		/// </summary>
		private void ResumePausedWatchers()
		{
			if (this._sweepWatchModeBefore > 0)
			{
				this._watchMode = this._sweepWatchModeBefore;
				this._watchTicks = 0;
				this._watchSignalSamples = 0;
				this._watchQuietSamples = 0;
				this._watchSignalPresent = false;
				this._watchLastAnnounceTick = 0;
				this.WatchDiag("WATCH resume mode=" + this._watchMode);
				return;
			}
			if (this._sweepMeterBefore && !this._signalMeterActive)
			{
				this._signalMeterActive = true;
				this._signalMeterTicks = 0;
				this._signalMeterFlushTicks = 0;
				this._signalMeterLastDb = float.NaN;
				this._signalMeterLastVerdict = null;
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("SIGNAL METER resume");
				}
			}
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
			bool sweep = this._sweepActive;
			this._sweepActive = false;
			this._scanActive = false;
			this._scanSampling = false;
			// 巡听的扫描阶段被手动调频打断：会话也要收掉，否则 _tourActive 悬着，
			// 下一次按 F9 变成"停止"而不是"开始"。这里不额外播报，
			// 理由同上面那段：他刚按的那一下已经在念了，再念一句会把它掐断。
			if (this._tourActive)
			{
				this.AbortTourState(true);
			}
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
			if (sweep)
			{
				// 全扫被用户打断：位置由他刚按的那下决定，不再还原；音量也不还原，
				// 新波段刚恢复了自己的音量，再写回旧值会把这个波段的格子带脏。
				// 但守听和监视是被我们暂停的，必须交还，否则他回来会发现守听没了。
				this.ResumePausedWatchers();
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				if (sweep)
				{
					this._accessibilityAnnouncer.Diag("SCANALL abort by user position=" + this._sweepPosition + "/" + this._sweepBands.Length + " band=" + this._activeBandIndex + " freq=" + this.Frequency);
				}
				this._accessibilityAnnouncer.Diag("SCAN abort by user band=" + this._activeBandIndex + " freq=" + this.Frequency);
			}
			this.ClearSweepState();
		}

		/// <summary>
		/// 结果并入信号列表，用户已经会上下键浏览、空格调谐，学习成本为零。
		/// 单段扫描按强度降序（与进列表时那句“最强的是”同一口径）；
		/// 全扫按频率升序：跨段电平不可比，而且“从低到高走一遍”正是它走过的顺序。
		/// </summary>
		private void LoadScanResultsIntoSignalList(bool byFrequency)
		{
			int count = this._scanFoundFrequencies.Count;
			int[] order = new int[count];
			for (int i = 0; i < count; i++)
			{
				order[i] = i;
			}
			Array.Sort(order, delegate(int a, int b)
			{
				if (byFrequency)
				{
					// 同频并列时按原序号收尾，保证同一份结果排两遍顺序一致。
					int frequencyOrder = this._scanFoundFrequencies[a].CompareTo(this._scanFoundFrequencies[b]);
					return (frequencyOrder != 0) ? frequencyOrder : a.CompareTo(b);
				}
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
			// 排序状态跟结果的实际顺序归位，免得继承上次进列表时的另一种顺序。
			this._signalListSort = byFrequency ? MainForm.SignalListSort.Frequency : MainForm.SignalListSort.Strength;
			this._signalListActive = true;
			this._scanFoundFrequencies.Clear();
			this._scanFoundLevels.Clear();
		}
	}
}
