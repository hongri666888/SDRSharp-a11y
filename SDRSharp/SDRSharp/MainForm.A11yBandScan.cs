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
		/// 每片等待的定时器节拍数，三十二拍约 1.1 秒（实测一拍约 34 毫秒）。
		/// 这片时间不是用来等增益收敛的，是用来采满八帧：帧间隔约 136 毫秒，
		/// 比频谱刷新窗口长，八帧才不会平均到同一帧上去。
		/// 十二片从 4.9 秒变成 13 秒，两轮约 30 秒；载波不断的段吃得消。
		/// </summary>
		private const int ScanTicksPerTile = 32;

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
		/// 单片内连采的帧数，以及每几拍采一帧。八帧、每四拍一采，
		/// 三十二拍的等待里正好落在第 32、28、…4、0 拍。
		/// 帧数决定平均的压制力度：噪声起伏按 1/√N 收敛，八帧约降 2.8 倍。
		/// 再加收益递减、时间却线性涨，八帧是这个取舍的拐点。
		/// </summary>
		private const int ScanSampleCount = 8;
		private const int ScanSampleStride = 4;

		/// <summary>片宽占显示带宽的比例。留 15% 重叠，避免滤波器滚降的边缘把信号吃掉。</summary>
		private const double ScanTileWidthRatio = 0.85;

		/// <summary>扫描结果的容量上限。跨一个波段可能上百个峰，封顶让内存占用恒定。</summary>
		private const int ScanResultLimit = 200;

		/// <summary>
		/// 巡听扫描阶段跑几轮。默认一轮，只扫不投票。
		/// 跑两轮要求同一个峰两次都出现，而深衰落的真台恰好只命中一轮
		/// （实测 9.83048 第一轮 25 分贝、第二轮 6 到 7 分贝），改两轮等于把「漏台」
		/// 搬回扫描层；一轮的代价只是假台会进试听，听完跳过就是。
		/// 上限定三轮：再多只是拖时间，噪声两轮就已经换过相位了。
		/// </summary>
		private static readonly int TourScanPasses = Math.Max(1, Math.Min(3, Utils.GetIntSetting("A11y.TourScanPasses", 1)));

		/// <summary>扫描轮次之间的停顿（毫秒），刚好够念一句轮次播报。</summary>
		private const int ScanLoopPauseMs = 2000;

		private bool _scanActive;
		/// <summary>本次扫描阶段要跑几轮。巡听默认两轮，后一轮复核前一轮的候选。</summary>
		private int _scanPassTotal = 1;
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
		// 片内多帧平均：逐点位累加分贝，收片时再除以帧数。
		// 原来存的是每帧的峰表、最后取最大值——那等于专门把噪声往上挑：
		// 一屏约一千六百个点位，纯噪声的最高点天然高于中位数八到十分贝，
		// 正好顶在门槛上。改成平均，噪声按 1/√N 收敛，载波原样留着。
		// 1.8.51 之前累加的是 0~255 显示字节：字节在高增益波段会顶死在 255，
		// 航空波段底噪只剩「高出底噪 3.7 分贝」的余量，永远够不到 8 分贝门槛，
		// 整段扫描恒报零个信号。现在累加的是未夹断的真实电平（dBFS）。
		/// <summary>片内逐点位累加的电平和（dBFS）。null 表示这片还没采过。</summary>
		private float[] _scanTileLevelSum;
		private int _scanTileFrames;
		/// <summary>某一帧某个点位读数无效时记入的占位电平：远低于任何真实电平，不会冒充峰。</summary>
		private const float ScanInvalidLevelDb = -300f;
		private readonly List<long> _scanFoundFrequencies = new List<long>();
		private readonly List<float> _scanFoundLevels = new List<float>();
		/// <summary>本次扫描交到结果表手里的峰总数，以及其中顶到显示上限（DisplayOffset）的个数。</summary>
		private int _scanAcceptedPeakCount;
		private int _scanCeilingPeakCount;

		// ---- 多轮扫描的交叉验证（投票）------------------------------------------
		// 片内三帧只隔两百多毫秒，噪声起伏是秒级的，三帧落在同一个抖动相位里，
		// 多数票形同虚设——实测航空段同一批噪声十几分钟里从两个波动到六个。
		// 轮与轮之间隔十几秒，噪声读数已经换了相位，真台却还钉在同一个频率上，
		// 这才是能把两者分开的物理依据。巡听默认跑两轮；全扫跨段不投票，仍按单轮收摊。
		private readonly List<long> _scanVoteFrequencies = new List<long>();
		private readonly List<float> _scanVoteLevels = new List<float>();
		private readonly List<int> _scanVoteHits = new List<int>();
		/// <summary>已经参与过投票的轮数。少于两轮时不投票，全放。</summary>
		private int _scanVoteRounds;

		// ---- 全频段扫描（M37）------------------------------------------------
		// 与 F9 的关系：F9 扫一个波段；全扫按频率升序把波段表走一遍，每段都用该段自己的
		// 原生模式与带宽（判定口径与 F9 段内一致），结果累积进同一个信号列表。
		// 不能"沿用当前模式扫完全部"：去重宽度取的是解调带宽的一半，
		// 用 AM 的六千赫去扫调频段，一个二百千赫宽的台会裂成十几条假信号。

		/// <summary>全扫是否在进行。停止、失败、用户插手三条路径都看它决定还原哪几样。</summary>
		private bool _sweepActive;
		/// <summary>
		/// 全扫开场白。不立刻播，留给第一段启动时拼成一句——分开播的话第一段会在
		/// 几十毫秒内把它盖掉（1.8.17 实测 24 毫秒），那 4 分多钟的时长和 Escape
		/// 提示，用户一次都听不到。
		/// </summary>
		private string _sweepIntroText;
		/// <summary>
		/// 排队中的段落名。开场白要念四五秒，第一段往往四秒就扫完了，
		/// 第二段的段名照旧立刻播就会把开场白尾巴切掉（1.8.18 实测只念到 83%，
		/// 第一段的波段名整段丢失）。排队到念完再报：段名晚一两秒不影响判断，
		/// 截掉半句却会让人以为程序卡了。
		/// </summary>
		private string _sweepPendingBandText;
		private int _sweepSpeechHoldUntil;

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
		private void ToggleBandScan()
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
			if (!this.EnsureSpectrumLevelsFresh("扫描"))
			{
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
			// 巡听的扫描阶段默认跑两轮：第一轮把候选都找出来，第二轮在原位置上复核。
			// 片内三帧只隔两百多毫秒，噪声起伏是秒级的，三帧落在同一个相位里，
			// 多数票形同虚设；轮间隔十几秒，噪声换了相位、真台还在原处，
			// 这才是能把两者分开的物理依据。
			this._scanPassTotal = (this._tourPending ? MainForm.TourScanPasses : 1);
			this._scanRound = 1;
			this._scanOriginFrequency = this.Frequency;
			this._scanOriginCenter = this.spectrumAnalyzer.CenterFrequency;
			this._scanOriginMuted = this._vfo.Muted;
			this._scanLastAppliedFrequency = this.Frequency;
			this._scanFoundFrequencies.Clear();
			this._scanFoundLevels.Clear();
			this._scanAcceptedPeakCount = 0;
			this._scanCeilingPeakCount = 0;
			this.ClearScanVote();
			this._scanActive = true;
			// 扫描时中心频率一路跳，不静音就是一连串爆音。
			this._vfo.Muted = true;
			this.UpdateMuteButton();
			StringBuilder stringBuilder = new StringBuilder();
			if (this._tourPending)
			{
				// 巡听的扫描阶段。这里只说"先扫一遍"，因为几个信号、每个停多久，
				// 都要扫完才知道，那时由 BeginTourListening 一次说清。
				stringBuilder.Append("开始巡听 ").Append(preset.Name);
				if (this._scanPassTotal > 1)
				{
					stringBuilder.Append("，先扫 ").Append(this._scanPassTotal).Append(" 遍，请稍等");
				}
				else
				{
					stringBuilder.Append("，先扫一遍，请稍等");
				}
				this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("SCAN start band=" + this._scanBandIndex + " min=" + this._scanBandMin + " max=" + this._scanBandMax + " tileWidth=" + this._scanTileWidth + " tiles=" + this._scanTileCount + " pass=" + this._scanPassTotal + " tour=1 originCenter=" + this._scanOriginCenter);
				}
				this.BeginScanRound();
				return;
			}
			stringBuilder.Append("开始扫描 ").Append(preset.Name).Append('，');
			// 波段边界必须用精确格式化：播报器的分辨率是 100 千赫，会把 526.5 千赫念成
			// 500 千赫、把 136.975 兆赫念成 137 兆赫。扫描范围照那样念，用户会以为扫的是别的范围。
			stringBuilder.Append(MainForm.FormatFrequencyForBand(this._scanBandMin)).Append(" 到 ").Append(MainForm.FormatFrequencyForBand(this._scanBandMax));
			stringBuilder.Append("，共 ").Append(this._scanTileCount).Append(" 片");
			if (this._scanPassTotal > 1)
			{
				stringBuilder.Append("，复核 ").Append(this._scanPassTotal).Append(" 轮");
			}
			stringBuilder.Append(this.OnceHint("band-scan", "。Escape 停止，F1 听快捷键"));
			this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SCAN start band=" + this._scanBandIndex + " min=" + this._scanBandMin + " max=" + this._scanBandMax + " tileWidth=" + this._scanTileWidth + " tiles=" + this._scanTileCount + " pass=" + this._scanPassTotal + " originCenter=" + this._scanOriginCenter);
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
			if (!this.EnsureSpectrumLevelsFresh("扫描"))
			{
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
			// 按毫秒累加再换算成秒：每段 3300、每片 850，整数除法的截断误差就没了。
			int estimatedMs = 0;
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
				estimatedMs += 3300 + tiles * 850;
			}
			if (queue.Count == 0)
			{
				this._accessibilityAnnouncer.Announce("没有落在设备范围内的波段，无法全频段扫描", false);
				return;
			}
			// 两个常数来自 2026-11-29 11:56 那次完整全扫的逐段日志：32 段 112 片共 201 秒，
			// 反算每段固定 3.3 秒、每片 0.85 秒，3.3×32 + 0.85×112 = 200.8，与实测差 0.2 秒。
			// 旧算法是「34 毫秒一拍 ×（片内 32 拍 + 小段预热 100 拍）」再加每段 1.9 秒，
			// 得出 259 秒，比实测多报 29%。偏差全在预热：小段实际只用 4.15 秒，
			// 旧算法给 6.39 秒——把「最多等 100 拍」当成了「必然等满 100 拍」。
			// 改成固定值后大段小段一起准，也不再依赖拍长这个随机器变化的量。
			int estimatedSeconds = (estimatedMs + 500) / 1000;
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
			this._scanPassTotal = 1;
			// 全扫是跨段累积，频率根本不可比，投票在这里没有意义；
			// 不清的话，上一轮巡听留下的轮次数会把跨段结果当成"重复度不足"全滤掉。
			this.ClearScanVote();
			this._scanRound = 1;
			this._scanOriginFrequency = this.Frequency;
			this._scanOriginCenter = this.spectrumAnalyzer.CenterFrequency;
			this._scanOriginMuted = this._vfo.Muted;
			this._scanLastAppliedFrequency = this.Frequency;
			this._scanFoundFrequencies.Clear();
			this._scanFoundLevels.Clear();
			this._scanAcceptedPeakCount = 0;
			this._scanCeilingPeakCount = 0;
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
			this._sweepIntroText = stringBuilder.ToString();
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SCANALL start bands=" + this._sweepBands.Length + " skipped=" + skipped + " tileWidth=" + tileWidth + " est=" + estimatedSeconds + " originBand=" + this._sweepOriginBandIndex + " originFreq=" + this._scanOriginFrequency + " originCenter=" + this._scanOriginCenter + " mode=" + this._sweepOriginDetector.ToString() + " volume=" + this._sweepOriginVolume + " watch=" + this._sweepWatchModeBefore + " meter=" + (this._sweepMeterBefore ? "1" : "0"));
			}
			if (!this.BeginSweepBand())
			{
				// 一段都没开起来：开场白还压在字段里，再不播就彻底没人知道了。
				if (this._sweepIntroText != null)
				{
					this._accessibilityAnnouncer.Announce(this._sweepIntroText, false);
					this._sweepIntroText = null;
				}
				this.StopBandScan(true, true);
			}
		}

		private void BeginScanRound()
		{
			this._scanTileIndex = 0;
			// 拒绝计数按轮计：本轮的 reject/dc 要能单独看，不能把上一轮甚至上一次
			// 手动刷信号列表的数字带进来。
			this._signalRejectedCount = 0;
			this._signalRejectedDcCount = 0;
			this._signalRejectedSample = string.Empty;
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
				string bandText = "第 " + (this._sweepPosition + 1) + " 段，" + preset.Name;
				if (this._sweepIntroText != null)
				{
					string mergedText = this._sweepIntroText + "。" + bandText;
					this._sweepIntroText = null;
					this._sweepSpeechHoldUntil = Environment.TickCount + EstimateSpeechMs(mergedText);
					this._accessibilityAnnouncer.Announce(mergedText, false);
				}
				else if (unchecked(Environment.TickCount - this._sweepSpeechHoldUntil) < 0)
				{
					// 上一句还在念，先压着，等 ScanTimerTick 发现念完了再补报。
					this._sweepPendingBandText = bandText;
				}
				else
				{
					this._sweepSpeechHoldUntil = Environment.TickCount + EstimateSpeechMs(bandText);
					this._accessibilityAnnouncer.Announce(bandText, false);
				}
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

		/// <summary>
		/// 补报排队中的段落名。只在扫描期间调用；一直没排空也不会漏到下一次全扫，
		/// 收摊时 ClearSweepState 会把它丢掉。
		/// </summary>
		private void FlushPendingSweepAnnouncement()
		{
			if (this._sweepPendingBandText == null)
			{
				return;
			}
			if (unchecked(Environment.TickCount - this._sweepSpeechHoldUntil) < 0)
			{
				return;
			}
			string text = this._sweepPendingBandText;
			this._sweepPendingBandText = null;
			this._sweepSpeechHoldUntil = Environment.TickCount + EstimateSpeechMs(text);
			this._accessibilityAnnouncer.Announce(text, false);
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
			// 排队中的段落名：上一句已经念完就补上，别一直压着。
			this.FlushPendingSweepAnnouncement();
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
					// 预热或轮间停顿到此结束：从这一拍开始按片计时，连采八帧。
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
			// 一片一秒出头，十三片就是十四秒没有半点声音，盲人分不清是在扫还是已经卡死。
			// 每四片报一次，两次之间留四秒多，够这一句念完。片数不足四片的不报——
			// 三秒钟的事，打断反而多余。
			// 两种情形不报：
			//   一、全频段扫描。每换一段自己有「第 N 段，波段名」，片数再插进来就是两套进度打架。
			//   二、只剩最后一片。这句要念三秒，而扫完紧接着就是巡听开场或扫描结果，
			//       必然从中间把它切掉 —— 报了等于没报，还多一条半截话（1.8.15 的副作用）。
			if (!this._sweepActive && (this._scanTileIndex % 4) == 0
				&& (this._scanTileCount - this._scanTileIndex) >= 2)
			{
				this._accessibilityAnnouncer.Announce("第 " + this._scanTileIndex + " 片，共 " + this._scanTileCount + " 片", false);
			}
			if (!this.MoveScanToCurrentTile())
			{
				this.StopBandScan(true, true);
				return;
			}
			this._scanWaitTicks = MainForm.ScanTicksPerTile;
		}

		/// <summary>
		/// 把本轮结果并进投票表，然后清空本轮数组。
		/// 合并宽度与结果列表同口径：同一个台在相邻两轮的落点会差几个点位，
		/// 用更窄的宽度会把它投成两条、各记一票，等于没过滤。
		/// 容量封顶按结果上限的三倍：循环扫描挂一整夜，噪声每轮都在新位置上冒，
		/// 不封顶表会线性长到上万条，内层查表变成每轮几百万次比较。
		/// 先到先得对真台有利——真台在前几轮就占了位，噪声是后来才挤进来的。
		/// </summary>
		private void AccumulateScanVote()
		{
			long mergeWidth = this.ResolveSignalMergeWidth();
			for (int i = 0; i < this._scanFoundFrequencies.Count; i++)
			{
				long frequency = this._scanFoundFrequencies[i];
				float level = this._scanFoundLevels[i];
				int hit = -1;
				for (int j = 0; j < this._scanVoteFrequencies.Count; j++)
				{
					long gap = this._scanVoteFrequencies[j] - frequency;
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
					this._scanVoteHits[hit] = this._scanVoteHits[hit] + 1;
					if (!float.IsNaN(level) && (float.IsNaN(this._scanVoteLevels[hit]) || level > this._scanVoteLevels[hit]))
					{
						this._scanVoteFrequencies[hit] = frequency;
						this._scanVoteLevels[hit] = level;
					}
				}
				else if (this._scanVoteFrequencies.Count < MainForm.ScanResultLimit * 3)
				{
					this._scanVoteFrequencies.Add(frequency);
					this._scanVoteLevels.Add(level);
					this._scanVoteHits.Add(1);
				}
			}
			this._scanVoteRounds++;
			this._scanFoundFrequencies.Clear();
			this._scanFoundLevels.Clear();
		}

		/// <summary>
		/// 一条投票项是否算通过。判据分两级：
		/// 电平已经到强信号门槛的，一轮就认——噪声要抖到二十五分贝以上几乎不可能；
		/// 擦着门槛的弱台要求两轮都在，因为这种台本身就容易被噪声压住漏检一轮，
		/// 一律要求两轮会把它连人带噪声一起删掉。只跑过一轮时全放（没得投）。
		/// </summary>
		private bool IsScanVoteAccepted(int index)
		{
			if (index < 0 || index >= this._scanVoteHits.Count)
			{
				return false;
			}
			int required = 1;
			if (this._scanVoteRounds >= 2)
			{
				float level = (index < this._scanVoteLevels.Count) ? this._scanVoteLevels[index] : float.NaN;
				bool strong = !float.IsNaN(level) && (level >= MainForm.StrongSignalDb);
				required = strong ? 1 : 2;
			}
			return this._scanVoteHits[index] >= required;
		}

		/// <summary>
		/// 收票：按 IsScanVoteAccepted 的判据把频率写回 _scanFound*。
		/// </summary>
		private void ApplyScanVoteToResults()
		{
			this._scanFoundFrequencies.Clear();
			this._scanFoundLevels.Clear();
			System.Text.StringBuilder voteText = new System.Text.StringBuilder();
			for (int i = 0; i < this._scanVoteFrequencies.Count; i++)
			{
				bool accepted = this.IsScanVoteAccepted(i);
				if (accepted)
				{
					this._scanFoundFrequencies.Add(this._scanVoteFrequencies[i]);
					this._scanFoundLevels.Add(this._scanVoteLevels[i]);
				}
				// 每条都留痕：只有看到频率、电平、命中轮数三样凑在一起，
				// 才能判断该删的被删了没有、不该删的有没有被误杀。
				if (voteText.Length > 0)
				{
					voteText.Append(' ');
				}
				voteText.Append(this._scanVoteFrequencies[i]).Append(':').Append(this._scanVoteLevels[i].ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append("/h").Append(this._scanVoteHits[i]).Append(accepted ? "/keep" : "/drop");
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SCAN vote rounds=" + this._scanVoteRounds + " candidates=" + this._scanVoteFrequencies.Count + " kept=" + this._scanFoundFrequencies.Count + " detail=" + voteText.ToString());
			}
		}

		/// <summary>按同一条判据数出通过了几条，供进度播报与诊断用。</summary>
		private int CountScanVoteKept()
		{
			int count = 0;
			for (int i = 0; i < this._scanVoteFrequencies.Count; i++)
			{
				if (this.IsScanVoteAccepted(i))
				{
					count++;
				}
			}
			return count;
		}

		/// <summary>投票表与轮次归零。开扫与被打断都要清，否则上一次的票会带进下一次。</summary>
		private void ClearScanVote()
		{
			this._scanVoteFrequencies.Clear();
			this._scanVoteLevels.Clear();
			this._scanVoteHits.Clear();
			this._scanVoteRounds = 0;
		}

		/// <summary>
		/// 收当前片：把片内积累的多帧电平和平均成一条包络，再在这一条上找峰。
		/// 噪声是随机的，平均会把它压下去；载波是恒定的，平均原样留着。
		/// 八帧平均后噪声起伏约降 2.8 倍，一屏的最高点从高于中位数八到十分贝
		/// 落到三分贝上下，真载波的七分贝这才分得出来。
		/// 平均对象是未夹断的真实电平（dBFS），不是 0~255 显示字节：
		/// 字节在高增益波段会顶死在 255，底噪与门槛一起撞顶，什么都找不出来。
		/// </summary>
		private void CollectCurrentTile()
		{
			int frames = this._scanTileFrames;
			float[] sum = this._scanTileLevelSum;
			int bins = (sum != null) ? sum.Length : 0;
			float displayOffset = (float)this.spectrumAnalyzer.DisplayOffset;
			float medianDb = float.NaN;
			float gateDb = float.NaN;
			int peaks = 0;
			int added = 0;
			int rejectedOutOfBand = 0;
			int rejectedDc = 0;
			if (frames > 0 && bins >= 5)
			{
				float[] averaged = new float[bins];
				for (int i = 0; i < bins; i++)
				{
					averaged[i] = sum[i] / (float)frames;
				}
				// 中位数而不是最小值：陷波和边缘滚降会把最低点压得很低，
				// 拿它当基准，整屏的判据就跟着陷波走。
				float[] sorted = (float[])averaged.Clone();
				Array.Sort(sorted);
				medianDb = sorted[bins / 2];
				// 门槛直接加在真实分贝上，与控件里 GetSignalsAboveNoise 同口径。
				gateDb = medianDb + (float)MainForm.WeakSignalDb;
				long mergeWidth = this.ResolveSignalMergeWidth();
				long centerFrequency = this.spectrumAnalyzer.CenterFrequency;
				double binWidth = (double)this.spectrumAnalyzer.DisplayedBandwidth / (double)bins;
				for (int i = 1; i < bins - 1; i++)
				{
					float current = averaged[i];
					if (float.IsNaN(current) || current < gateDb)
					{
						continue;
					}
					if (averaged[i - 1] > current || averaged[i + 1] > current)
					{
						continue;
					}
					// peaks 记的是过门槛的局部极大值，added 记的是滤完之后真进了结果的；
					// 两个数差得远说明门槛没问题、是后置过滤吃掉了，排查时一眼能分开。
					peaks++;
					long frequency = this.spectrumAnalyzer.GetFrequencyAtBin(i);
					if (frequency <= 0L)
					{
						continue;
					}
					// 片的边缘会伸到波段外，这里按波段硬钳，理由与信号列表一致。
					if (frequency < this._scanBandMin || frequency > this._scanBandMax)
					{
						this._signalRejectedCount++;
						rejectedOutOfBand++;
						continue;
					}
					if (MainForm.DcSpikeBins > 0 && binWidth > 0.0)
					{
						double offCenter = Math.Abs((double)(frequency - centerFrequency));
						if (offCenter < binWidth * (double)MainForm.DcSpikeBins)
						{
							this._signalRejectedDcCount++;
							rejectedDc++;
							continue;
						}
					}
					// 孤立尖峰判据在平均包络上停用，理由必须留在这里：
					// 它是为单帧数据设计的——单帧噪声的邻居本身就高，一个真载波只比邻居
					// 高四五分贝，判据抓不到它。八帧平均把邻居压回中位数以后，真载波
					// 反而变成「比邻居高十二分贝的单点位尖峰」，正好被这条判据全部误杀。
					// 平均本身已经把随机尖峰压掉 2.8 倍，这道闸留给信号列表那条实时路径。
					// 电平就是「高于底噪多少」：与门槛比的是同一个量，不再跨帧相减。
					float level = current - medianDb;
					this.AddScanResult(frequency, level, mergeWidth);
					added++;
					// 饱和计数：峰顶到了显示上限（DisplayOffset，默认 -20 dBFS）。
					// 盲人看不见频谱画面，过半峰值都顶在显示上限时，强度分级已经
					// 分不清真台和互调产物，必须在收摊时提醒降低增益重扫。
					this._scanAcceptedPeakCount++;
					if (current >= displayOffset - 0.2f)
					{
						this._scanCeilingPeakCount++;
					}
				}
			}
			this.ResetTileFrames();
			// 每片留一行：中位数与门槛都是真实电平（dBFS），能直接对着纵轴刻度看。
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				System.Globalization.CultureInfo invariant = System.Globalization.CultureInfo.InvariantCulture;
				this._accessibilityAnnouncer.Diag("SCAN tile idx=" + (this._scanTileIndex + 1) + "/" + this._scanTileCount + " center=" + this.spectrumAnalyzer.CenterFrequency + " frames=" + frames + " median=" + medianDb.ToString("0.0", invariant) + " gate=" + gateDb.ToString("0.0", invariant) + " bins=" + bins + " peaks=" + peaks + " added=" + added + " out=" + rejectedOutOfBand + " dc=" + rejectedDc);
			}
		}

		/// <summary>本片的累加器归零。换片、换段、收摊都要清，否则上一片的和会带进下一片。</summary>
		private void ResetTileFrames()
		{
			this._scanTileLevelSum = null;
			this._scanTileFrames = 0;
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

		/// <summary>
		/// 采一帧进累加器：逐点位把真实电平（dBFS）加进去，不是抽峰。
		/// 必须先得到整条平均包络再找峰，噪声才压得下去；
		/// 只抽峰再取最大值，等于把噪声最高那一下专门挑出来当信号。
		/// </summary>
		private void CaptureScanSample()
		{
			if (this._scanTileFrames >= MainForm.ScanSampleCount)
			{
				return;
			}
			int bins = this.spectrumAnalyzer.SpectrumBinCount;
			if (bins <= 0)
			{
				return;
			}
			// 控件宽度变了点位就变了，长度不一致必须重来，否则会把两套点位加在一起。
			if (this._scanTileLevelSum == null || this._scanTileLevelSum.Length != bins)
			{
				this._scanTileLevelSum = new float[bins];
				this._scanTileFrames = 0;
			}
			for (int i = 0; i < bins; i++)
			{
				float level = this.spectrumAnalyzer.GetLevelInDb(i);
				// 读数无效时记一个远低于任何真实电平的占位值：
				// 浮点累加器的初值是 0，而 0 分贝等于满格信号，不占位反而会造出假峰。
				this._scanTileLevelSum[i] += float.IsNaN(level) ? MainForm.ScanInvalidLevelDb : level;
			}
			this._scanTileFrames++;
		}

		/// <summary>
		/// 扫描前确认频谱真的在更新。视图选「瀑布图」或「无」、或者面板被收起时，
		/// 频谱分析仪不渲染，逐点位读到的都是上一帧旧值：八帧平均等于同一帧复制八份，
		/// 每一片都会在「当前中心频率所在的位置」上复现同一组假信号。
		/// 信号监视早就有同款守卫（可见性 + 一秒陈旧），扫描这边原先只判了 SpectrumBinCount。
		/// </summary>
		private bool EnsureSpectrumLevelsFresh(string action)
		{
			if (this.spectrumAnalyzer == null || !this.spectrumAnalyzer.Visible
				|| this.spectrumPanel == null || !this.spectrumPanel.Visible)
			{
				this._accessibilityAnnouncer.Announce("频谱没显示，没法" + action + "。请把视图切到频谱分析仪或两者，再试一次", false);
				return false;
			}
			if ((DateTime.Now - this._lastSpectrumLevelUpdate).TotalMilliseconds > 1000.0)
			{
				this._accessibilityAnnouncer.Announce("频谱数据还没更新，没法" + action + "，请稍后再试", false);
				return false;
			}
			return true;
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
			// 轮次没跑满就先跑完再进下一阶段。第一轮把候选都找出来，
			// 第二轮在原位置复核：轮间隔十几秒，噪声早换了相位，真台还钉在原处。
			if (this._scanRound < this._scanPassTotal)
			{
				int found = this._scanFoundFrequencies.Count;
				// 清单必须在并票之前取：AccumulateScanVote 会把本轮数组清空，
				// 之后再取只能拿到空串，这条日志就永远看不出找到了什么。
				string roundList = this.DescribeScanResultList();
				// 本轮到此为止：并进投票表后清空本轮数组，避免并集累积越扫越多。
				this.AccumulateScanVote();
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
					this._accessibilityAnnouncer.Diag("SCAN round end round=" + (this._scanRound - 1) + " found=" + found + " voteRounds=" + this._scanVoteRounds + " kept=" + this.CountScanVoteKept() + " lastTileNoise=" + this.spectrumAnalyzer.GetNoiseFloorInDb().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " lastTileSpan=" + this.spectrumAnalyzer.GetSpectrumSpanInDb().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " rejected=" + this._signalRejectedCount + " dc=" + this._signalRejectedDcCount + " rej=" + this._signalRejectedSample + " list=" + roundList);
				}
				// 每轮报一句进度，否则这段安静得让人以为程序卡了。
				// 这时候还没复核完，不能报"稳定"——那等于把噪声当成了确认过的台；
				// 复核后到底剩几个，由试听开场那一句统一说。
				this._accessibilityAnnouncer.Announce("第 " + (this._scanRound - 1) + " 轮，找到 " + found + " 个，正在复核", false);
				return;
			}
			// 巡听（M39）：扫描这几趟跑完了，接着进试听阶段，不走下面的收摊逻辑。
			// 收摊会还原频率与中心，而巡听正要拿它们当基准；它还会把结果并进列表
			// 并播上下键浏览，与巡听的开场撞车。这两件事都由巡听自己按顺序做。
			if (this._tourPending)
			{
				// 巡听不走 StopBandScan 的收摊，收票得自己来：
				// 先把最后一轮并进投票表，再按命中轮数过滤，然后才进去试听。
				this.AccumulateScanVote();
				this.ApplyScanVoteToResults();
				this.BeginTourListening();
				return;
			}

			if (this._sweepActive)
			{
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("SCANALL band end idx=" + this._scanBandIndex + " position=" + (this._sweepPosition + 1) + "/" + this._sweepBands.Length + " found=" + this._scanFoundFrequencies.Count + " rejected=" + this._signalRejectedCount + " dc=" + this._signalRejectedDcCount);
				}
				this._sweepPosition++;
				// 上一段最后一帧的样本不能带进下一段：换段后频谱内容完全不同，
				// 留着会让下一段的第一片拿旧样本凑多数票。
				this.ResetTileFrames();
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
			this.ResetTileFrames();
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
			// 扫描阶段被中途停掉（Escape、切波段、失败）：最后一轮往往只扫到一半，
			// 先把手上这半轮并进投票表，再按命中轮数过滤。不并会白扫最后一轮；
			// 不过滤就退回并集累积，越扫越多——那正是这次要治的病。
			if (!sweep && this._scanVoteRounds > 0)
			{
				this.AccumulateScanVote();
				this.ApplyScanVoteToResults();
			}
			int count = this._scanFoundFrequencies.Count;
			// 撞顶提示必须在这里算：LoadScanResultsIntoSignalList 末尾会把 _scanFound* 清空，
			// 之后再算永远是零条，那句提醒从来没有机会出现（1.8.2 之前一直如此）。
			string saturation = (count > 0) ? this.DescribeScanSaturation() : null;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SCAN stop rounds=" + this._scanRound + " voteRounds=" + this._scanVoteRounds + " found=" + count + " restoredCenter=" + this._scanOriginCenter + " restoredFreq=" + this._scanOriginFrequency + " actualCenter=" + this.spectrumAnalyzer.CenterFrequency + " actualFreq=" + this.Frequency + " noise=" + this.spectrumAnalyzer.GetNoiseFloorInDb().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ceil=" + this.DescribeScanCeiling().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " rejected=" + this._signalRejectedCount + " dc=" + this._signalRejectedDcCount + " list=" + this.DescribeScanResultList());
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
			// 扫完就落在列表里，此刻最该知道怎么浏览。与主动打开列表共用同一条一次性提示，
			// 谁先到谁播。Home / End、R、L、导出一律交给裸 F1（MainForm.cs:7828 已念全），
			// 这句只留三件必做的事——原来带键位表是 40 字，一句就占掉十来秒。
			string hint = this.OnceHint("signal-list", "。上下键浏览，空格调到此处，Escape 退出");
			stringBuilder.Append(hint ?? "。上下键浏览，空格调到此处，Escape 退出");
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
			this._sweepIntroText = null;
			this._sweepPendingBandText = null;
			this._sweepSpeechHoldUntil = 0;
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
		/// 显示上限（dBFS）：纵轴顶端对应的真实电平（DisplayOffset，默认 -20）。
		/// 高于它的信号在画面上一样顶格，0~255 字节在这里封顶 255；
		/// 扫描的饱和判断看的就是平均包络有没有顶到这条线。
		/// </summary>
		private float DescribeScanCeiling()
		{
			return (float)this.spectrumAnalyzer.DisplayOffset;
		}

		/// <summary>
		/// 过半峰值都顶到显示上限时，提醒降低射频增益。
		/// 盲人看不见瀑布图，增益开过头只会听到一大堆“很强”的信号，
		/// 分不清哪是真台哪是互调产物——这个判断只能由程序替他说出来。
		/// 1.8.50 及以前这里拿扫描存下的「高于底噪」去比 DisplayRange，
		/// 两者连量纲都对不上（一个是差值、一个是纵轴总高），条件几乎永不成立；
		/// 现在改为收片时直接数平均包络顶到 DisplayOffset 的峰。
		/// </summary>
		private string DescribeScanSaturation()
		{
			int total = this._scanAcceptedPeakCount;
			if (total < 3)
			{
				return null;
			}
			int clipped = this._scanCeilingPeakCount;
			if (clipped * 2 < total)
			{
				return null;
			}
			return "扫到的峰值里有 " + clipped + " 个顶到显示上限 " + MainForm.FormatDecibels(this.DescribeScanCeiling()) + "，可能增益过高或前端过载，建议降低射频增益后重扫";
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
			this.ResetTileFrames();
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
			this._scanAcceptedPeakCount = 0;
			this._scanCeilingPeakCount = 0;
			this.ClearScanVote();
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
			// 扫描存的已经是「高于底噪多少」，每条自带基准，所以这里没有统一底噪可记；
			// 置 NaN 让「再减一次底噪」的路径整条失效，分级改由 DescribeDeltaLevel 直接判。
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
			// 1.8.63：扫描结果自动落盘，关掉程序再开按 Ctrl+Shift+6 还能调出来。
			// 放在排序定下来之后，存进去的行序与当时念的「最强的是」「最低的是」一致。
			this.SaveScanResultsToDisk();
		}
	}
}
