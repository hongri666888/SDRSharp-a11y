using System;
using System.Text;
using System.Windows.Forms;

namespace SDRSharp
{
	public partial class MainForm
	{
		// 巡听（M39）：扫一遍当前波段，再逐个停在信号上让人听。
		//
		// 原有的两条路各管一头，中间那段是空的：
		//   F9 扫描 / S 全扫   扫完把频点和电平写进列表，全程静音 —— 知道"哪里有东西"，但听不到。
		//   守听               盯住一个频点等它出现 —— 只听得到这一个。
		// "一个一个台听过去"没有对应操作。盲人看不到瀑布，想找一个台要么手动转频，
		// 要么全扫完在列表里翻，而列表只有频点和分贝，没听过就不知道那是什么台。
		//
		// 这里分两个阶段，不边扫边停：
		//   一、扫描完全沿用 F9 既有那条路（BeginScanRound 到 FinishScanRound），不改一个字节。
		//   二、扫完拿到已合并去重的峰，按强度从强到弱逐个停留 TourStaySeconds 秒。
		// 为什么不边扫边停：扫描的动作是"移中心频率"，一片里有三个峰时，第二第三个峰
		// 用扫描的方式根本挪不过去；而且总时长没法预告，人不知道要坐多久。
		//
		// 两个必须记住的既有事实（都在 A11yBandScan.cs 里核过）：
		//   一、扫描全程 _vfo.Muted = true（:186），停下来的那一刻不解除静音就是哑的。
		//   二、扫描停的位置是片中心，不是峰（MoveScanToCurrentTile :477）。片宽是
		//       显示带宽的零点八五倍，强台常在边缘，所以停留必须自己把 VFO 挪到峰上。

		/// <summary>
		/// 每个信号停留多少秒，指纯听的时间，报名那一句不算在内。
		/// 十秒：连续载波（广播、导航、通播）够听出是谁；话音类若只听到半句，
		/// 按左方向键回到上一个即可，不会跳过。
		/// 走配置 A11y.TourStaySeconds，改完重启就生效，不必重新编译。
		/// </summary>
		private static readonly int TourStaySeconds = Math.Max(2, Math.Min(60, SDRSharp.Radio.Utils.GetIntSetting("A11y.TourStaySeconds", 10)));

		/// <summary>
		/// 报名那句大概念多久，只用来算开场白里的总时长。
		/// 实测中位二十九个字、调频段三十四五个字，按一百二十毫秒一个字约四秒。
		/// 跳过台不占停留，所以总时长只是估计值。
		/// </summary>
		private const int TourAnnounceSeconds = 4;

		/// <summary>巡听定时器间隔。只用来判超时和检测手动调频，一百毫秒足够，不必像扫描那样二十毫秒。</summary>
		private const int TourTickMs = 100;

		/// <summary>
		/// 搬完中心到开始计停留之间留多久。频谱要一帧新的才算数，
		/// 拿到旧帧等于还在量上一个频率。三百五十毫秒够换两帧，人耳察觉不到。
		/// </summary>
		private const int TourConfirmMs = 350;

		/// <summary>
		/// 跳过提示念完要占的时间。「已消失，跳过」六个字，再快也得一秒上下，
		/// 而下一台的复核默认只等 TourConfirmMs —— 三百多毫秒后就被「第 3 个」打断，
		/// 实测 10:51:31 那次两条相隔 437 毫秒，用户只听到后半句。
		/// 跳过时把下一台的复核推后这么多，念完再走。
		/// </summary>
		private const int TourSkipAnnounceMs = 1100;

		/// <summary>整个巡听会话（含扫描阶段）是否在进行。F9 再按一次以它为准。</summary>
		private bool _tourActive;

		/// <summary>扫描阶段跑完要接着进试听阶段。FinishScanRound 靠它分流。</summary>
		private bool _tourPending;

		/// <summary>已经进到试听阶段。空格、左方向键、手动调频检测都看它。</summary>
		private bool _tourListening;

		/// <summary>循环巡听（Ctrl+F9）：听完最后一个回到第一个继续。</summary>
		private bool _tourLoop;

		private long[] _tourFrequencies = new long[0];
		private float[] _tourLevels = new float[0];

		/// <summary>当前停在列表里的第几个，从零开始。</summary>
		private int _tourIndex;

		/// <summary>循环巡听到第几轮，从 1 开始。</summary>
		private int _tourRound = 1;

		/// <summary>
		/// 本次会话真正停下来听的台数。复核判定已消失而跳过的不算——
		/// 那些台耳朵一下都没进，算进去会让收尾那句"听了 13 个"与实际不符。
		/// </summary>
		private int _tourListened;

		private Timer _tourTimer;

		/// <summary>本步的到期时刻。用时刻而不是倒数拍数：定时器偶有抖动，倒数会越走越偏。</summary>
		private DateTime _tourDeadline;

		/// <summary>刚搬完中心，还没确认这个台现在到底还在不在。</summary>
		private bool _tourConfirmPending;

		/// <summary>确认时刻。见 TourConfirmMs。</summary>
		private DateTime _tourConfirmAt;

		/// <summary>
		/// 这次复核为了等朗读让路而推后的次数。一拍 250 毫秒，封顶 80 拍（20 秒）。
		/// 只做兜底：读屏卡死或用户正用别的东西时，不能把巡听无限期停在这里。
		/// </summary>
		private int _tourConfirmDefers;

		/// <summary>
		/// 没有争渡时按字数估出来的「上一句念完」时刻。有争渡时用朗读状态，不用这个值。
		/// </summary>
		private DateTime _tourSpeakUntil = DateTime.MinValue;

		/// <summary>
		/// 本轮连续跳过几个。连续跳满一轮说明这个波段已经静默，收摊，
		/// 不能继续空转——循环巡听会一直念"已消失"念到天亮。
		/// </summary>
		private int _tourSilentSkips;

		private DateTime _tourStartedAt;

		/// <summary>巡听开始前的频率、频谱中心、静音与守听状态，收摊时照原样还回去。</summary>
		private long _tourOriginFrequency;
		private long _tourOriginCenter;
		private bool _tourOriginMuted;
		private int _tourOriginWatchMode = -1;

		/// <summary>
		/// 本步设定之后读回来的频率。用户一动手就会被比较出来：
		/// 我们只在这一步开始时写过一次，之后它自己变了，只能是有人调了。
		/// </summary>
		private long _tourStepFrequency;

		/// <summary>
		/// 裸 F9：巡听当前波段。Ctrl+F9：循环巡听。
		/// 会话进行中按同一个键就是停 —— 与扫描、全扫的习惯一致，不用另记一个停的键。
		/// </summary>
		private void ToggleListenTour(bool loop)
		{
			if (this._tourActive)
			{
				// 还在扫描阶段就停：回到原位，因为一个台都还没开始听。
				// 已经在听了就停：停在当前这个台（他是主动停的，说明这个台还想继续听）。
				this.StopListenTour(true, !this._tourListening, this._tourListening ? "key" : "scan");
				return;
			}
			if (this._sweepActive)
			{
				this._accessibilityAnnouncer.Announce("正在全频段扫描，先按 S 或 Escape 停止，再开巡听", false);
				return;
			}
			if (this._scanActive)
			{
				// 普通扫描进行中按 F9 就是停，保持 1.7.x 以来的原行为。
				this.StopBandScan(true, true);
				return;
			}
			if (this._audioRecorder != null)
			{
				// 与全扫、清空数据同一个口径：录音必须由用户自己停。
				// 替他停只会让他回来发现文件被腰斩，还不知道为什么。
				this._accessibilityAnnouncer.Announce("正在录音，先按 Ctrl 加 R 停止录音，再开巡听", false);
				return;
			}

			this._tourActive = true;
			this._tourPending = true;
			this._tourListening = false;
			// 从按下这一下开始计时。放在扫描之后的话，"没信号"那条日志会用
			// DateTime.MinValue 相减，写出一个荒唐的秒数。
			this._tourStartedAt = DateTime.Now;
			this._tourLoop = loop;
			this._tourIndex = 0;
			this._tourRound = 1;
			this._tourListened = 0;
			this._tourFrequencies = new long[0];
			this._tourLevels = new float[0];

			// 基准必须在扫描开始前取。扫描会把频率和中心挪到最后一片，
			// 到那时再取，收摊还原的就是扫描中途的位置，不是用户原来所在的地方。
			this._tourOriginFrequency = this.Frequency;
			this._tourOriginCenter = (this.spectrumAnalyzer != null) ? this.spectrumAnalyzer.CenterFrequency : 0L;
			this._tourOriginMuted = this._vfo.Muted;
			this._tourOriginWatchMode = -1;
			if (this._watchMode != 0)
			{
				// 守听全程盯着一个频点，巡听每个台都在动，两个一起跑只会互相打架。
				// 与全扫一样：先关掉记下来，走的时候还回去。
				this._tourOriginWatchMode = this._watchMode;
				this._watchMode = 0;
			}

			this.ToggleBandScan();
			if (!this._scanActive)
			{
				// 扫描没能起来（没有可扫的波段、频谱没准备好、设备不能调谐）。
				// 原因它自己已经念过了，这里只把会话收回，不留一个半开的状态 ——
				// 否则下一次按 F9 会变成"停止"而不是"开始"。
				this.AbortTourState(true);
			}
		}

		/// <summary>
		/// 念一段巡听提示，并顺手记下它大概什么时候念完。
		/// 有争渡时用 ZdsrSpeech.GetState 精确判断，这里只留一个空值；
		/// 没有争渡（NVDA、讲述人走可访问名称那条路）读不到朗读状态，
		/// 只能按字数估：每字一百二十毫秒、再留四百毫秒起步（实测中位数一百零八）。估多了只是多等一会儿，
		/// 估少了就会重演 1.8.14 那次的「开场白只念一半」。
		/// </summary>
		private void AnnounceTourText(string text)
		{
			if (string.IsNullOrEmpty(text))
			{
				return;
			}
			bool fallback = ZdsrSpeech.GetState() < 0;
			this._tourSpeakUntil = fallback
				? DateTime.Now.AddMilliseconds(MainForm.EstimateSpeechMs(text))
				: DateTime.MinValue;
			this._accessibilityAnnouncer.Announce(text, false);
		}

		/// <summary>
		/// 按字数估一段话念完要多久（实测中位数一百零八毫秒每字，这里按一百二十算，宁可多等）。
		/// 两处用它：没有争渡时判断朗读是否结束，以及把报名时间从停留时间里补回来。
		/// </summary>
		private static int EstimateSpeechMs(string text)
		{
			if (string.IsNullOrEmpty(text))
			{
				return 0;
			}
			return Math.Min(8000, 400 + 120 * text.Length);
		}

		/// <summary>
		/// 扫描阶段跑完，接着进试听阶段。由 FinishScanRound 调用。
		/// 这里不调 StopBandScan：那条路会还原频率与中心（巡听正要拿它们当基准）、
		/// 会把结果并入列表并播"上下键浏览"，与巡听的开场撞车。
		/// </summary>
		private void BeginTourListening()
		{
			this._tourPending = false;
			this.AbandonScanStage();

			int count = this._scanFoundFrequencies.Count;
			if (count == 0)
			{
				this.RestoreTourOrigin();
				this.AbortTourState(true);
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("TOUR stop reason=empty elapsed=" + (int)(DateTime.Now - this._tourStartedAt).TotalSeconds);
				}
				this._accessibilityAnnouncer.Announce("这个波段的频率范围里没有明显信号", false);
				return;
			}

			this._tourFrequencies = this._scanFoundFrequencies.ToArray();
			this._tourLevels = this._scanFoundLevels.ToArray();
			this.SortTourByStrength();

			// 结果并入信号列表，听完之后按 F8 还能翻、还能导出。
			// 但 LoadScanResultsIntoSignalList 末尾会把列表设成激活、接管方向键，
			// 而巡听正要用空格和左方向键，所以立刻把激活状态收回 —— 数据留着，键盘不留。
			this.LoadScanResultsIntoSignalList(false);
			this._signalListActive = false;

			this._tourListening = true;
			this._tourStartedAt = DateTime.Now;
			this.EnsureTourTimer();
			this.AnnounceTourText(this.BuildTourStartText());
			this.BeginTourStop("stay");
		}

		/// <summary>
		/// 把扫描阶段就地收掉：停定时器、清样本、置非激活。
		/// 不还原位置、不播报，这两件事归巡听自己管。
		/// </summary>
		private void AbandonScanStage()
		{
			if (this._scanTimer != null)
			{
				this._scanTimer.Stop();
				this._scanTimer.Tick -= this.ScanTimerTick;
				this._scanTimer.Dispose();
				this._scanTimer = null;
			}
			this._scanActive = false;
			this._scanSampling = false;
			this.ResetTileFrames();
		}

		/// <summary>
		/// 按强度从强到弱排序。存活的电平可能含 NaN（跨片底噪对不齐时有），
		/// 全部排到最后：NaN 比较永远为假，不单独处理会得到无法预期的顺序。
		/// 重新分配数组而不是原地交换 —— 原地交换会让正在读的地方看到半新半旧。
		/// </summary>
		private void SortTourByStrength()
		{
			int count = this._tourFrequencies.Length;
			int[] order = new int[count];
			for (int i = 0; i < count; i++)
			{
				order[i] = i;
			}
			Array.Sort(order, delegate(int a, int b)
			{
				float left = (a < this._tourLevels.Length) ? this._tourLevels[a] : float.NaN;
				float right = (b < this._tourLevels.Length) ? this._tourLevels[b] : float.NaN;
				bool leftInvalid = float.IsNaN(left);
				bool rightInvalid = float.IsNaN(right);
				if (leftInvalid || rightInvalid)
				{
					if (leftInvalid && rightInvalid)
					{
						return a.CompareTo(b);
					}
					return leftInvalid ? 1 : -1;
				}
				int compare = right.CompareTo(left);
				if (compare != 0)
				{
					return compare;
				}
				// 强度并列时按原顺序收尾，保证同一份数据排两遍结果一致。
				return a.CompareTo(b);
			});
			long[] frequencies = new long[count];
			float[] levels = new float[count];
			for (int i = 0; i < count; i++)
			{
				frequencies[i] = this._tourFrequencies[order[i]];
				levels[i] = (order[i] < this._tourLevels.Length) ? this._tourLevels[order[i]] : float.NaN;
			}
			this._tourFrequencies = frequencies;
			this._tourLevels = levels;
		}

		/// <summary>停在当前这一个台，重新起 TourStaySeconds 秒计时。action 只用于日志（stay / next / prev）。</summary>
		private void BeginTourStop(string action, int confirmDelayMs = TourConfirmMs)
		{
			if (!this._tourListening || this._tourIndex < 0 || this._tourIndex >= this._tourFrequencies.Length)
			{
				return;
			}
			long frequency = this._tourFrequencies[this._tourIndex];
			// 中心搬到峰上。只动 VFO 不行：峰离开频谱中心超过半个显示带宽，解调出来的就不是它了；
			// 扫描本来也是"移中心、VFO 跟着走"（MoveScanToCurrentTile），这里与它一致。
			bool suppressBandConstraint = this._suppressBandConstraint;
			this._suppressBandConstraint = true;
			try
			{
				this.UpdateCenterFrequency(frequency, true, false);
				// UpdateCenterFrequency 是"整体平移"：中心走多少、VFO 跟着走多少，两者的间距不变。
				// 可用户平时 VFO 与中心本来就不重合 —— 前端 IF 偏移让两者差着十几到四十多万赫兹，
				// 平移之后 VFO 仍差那一截：人停在峰上，耳朵收着的却是隔壁。1.8.7 首测就是这个毛病。
				// 所以中心搬完再补一刀，把 VFO 精确落到峰上。
				// 目标必须是原始的峰，不能取中心：中心有硬下限（usableSpectrumWidth × tuningLimit，
				// 2.16 兆采样时是 864 千赫），中波段五百多千赫的峰搬不过去，中心被抬到 864 千赫。
				// 拿中心当目标，VFO 就跟着被抬走 —— 1.8.8 首测就是这么错的，528.9 千赫的台被拽到 864。
				// 峰搬不过去不要紧，它与中心的距离仍在半个带宽以内，解调照样对准它。
				if (this.Frequency != frequency)
				{
					this.Frequency = frequency;
				}
			}
			finally
			{
				this._suppressBandConstraint = suppressBandConstraint;
			}
			// 读回实际值：波段约束或调谐范围可能把边界上的峰钳一下（补刀也会跟着钳），
			// 后面靠"频率变了没有"判断用户插没插手，必须跟我们设下去的一致。
			// 日志里 freq 与 actual 应当相等；不等就是还有东西在钳 VFO。
			this._tourStepFrequency = this.Frequency;
			if (!this._tourOriginMuted)
			{
				// 扫描把它静音了，停下来的这一刻必须放开，否则停下来也是哑的。
				this._vfo.Muted = false;
				this.UpdateMuteButton();
			}
			// 先确认它现在还在不在，再决定停不停。扫描给的读数是几十秒前的快照，
			// 航空、海事、业余这些按需发射的台，扫到之后常常早就停了，
			// 停下来的十秒只是对着一个空频率（实测 10:09 扫到的四个台，
			// 十点三十五分在同一段一个都测不到了）。
			this._tourConfirmPending = true;
			this._tourConfirmDefers = 0;
			this._tourConfirmAt = DateTime.Now.AddMilliseconds(confirmDelayMs);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				float level = (this._tourIndex < this._tourLevels.Length) ? this._tourLevels[this._tourIndex] : float.NaN;
				this._accessibilityAnnouncer.Diag("TOUR step index=" + (this._tourIndex + 1) + "/" + this._tourFrequencies.Length + " round=" + this._tourRound + " freq=" + frequency + " actual=" + this._tourStepFrequency + " level=" + MainForm.FormatDbForDiag(level) + " action=" + action);
			}
		}

		/// <summary>往后走一个。到末尾时：循环就回第一个，不循环就收摊。</summary>
		private void AdvanceTour(string action)
		{
			int next = this._tourIndex + 1;
			bool silent = (action == "silent");
			if (next < this._tourFrequencies.Length)
			{
				this._tourIndex = next;
				if (silent)
				{
					this.AnnounceTourText("已消失，跳过");
					// 念完这句再复核下一台，不然三百多毫秒就被下一句盖过去。
					this.BeginTourStop(action, TourConfirmMs + TourSkipAnnounceMs);
				}
				else
				{
					this.BeginTourStop(action);
				}
				return;
			}
			if (this._tourLoop)
			{
				this._tourRound++;
				this._tourIndex = 0;
				// 循环时安静得让人以为程序卡了，换轮要报一句，和扫描每轮报进度同一个道理。
				// 总数在第一次停台时已经报过，换轮只报轮次。
				string roundBanner = "第 " + this._tourRound + " 轮";
				if (silent)
				{
					// 这一轮最后一个台也没了：两句是同一个瞬间的事，分开播后一条必然打断前一条
					// （实测 10:52:35 两条同一个毫秒发出），合成一句才听得全。
					roundBanner = "已消失，跳过。" + roundBanner;
				}
				this.AnnounceTourText(roundBanner);
				this.BeginTourStop(action, silent ? (TourConfirmMs + TourSkipAnnounceMs) : TourConfirmMs);
				return;
			}
			this.StopListenTour(true, true, "done");
		}

		/// <summary>往回走一个。已经第一个了就说明一声，不重开计时 —— 重开等于把停留时间重来一遍，人会以为按错了。</summary>
		private void TourPrevious()
		{
			if (this._tourIndex <= 0)
			{
				this._accessibilityAnnouncer.Announce("已经是第一个了", false);
				return;
			}
			this._tourIndex--;
			this.BeginTourStop("prev");
		}

		private void TourTimerTick(object sender, EventArgs e)
		{
			if (!this._tourListening)
			{
				this.DisposeTourTimer();
				return;
			}
			// 打开了列表或读屏区，说明他想用键盘翻东西，巡听立刻让位。
			// 不让的话，停留时间一到它会把频率跳走，而他正在看列表，完全不知道为什么。
			if (this._signalListActive || this._recordingListActive || this._favoriteListActive
				|| this._spectrumReaderActive || this._waterfallReaderActive)
			{
				this.StopListenTour(true, false, "ui");
				return;
			}
			// 我们自己只在这一步开始时写过一次频率，之后它自己变了，只能是用户调的。
			// 扫描遇到这个会中止，巡听不能：巡听本来就是边听边操作的。
			// 这里的取舍是尊重手动 —— 立刻收摊，不要再等停留时间到。
			if (this.Frequency != this._tourStepFrequency)
			{
				this.StopListenTour(true, false, "manual");
				return;
			}
			if (this._tourConfirmPending)
			{
				if (DateTime.Now < this._tourConfirmAt)
				{
					return;
				}
				// 上一句还在念就再等一拍。开场白五六十个字，1.8.14 之前实测只念了 435 毫秒
				// 就被第一个台的播报打断，空格、左方向键、Escape 三个键的说明一次都没听全。
				// 有争渡时用朗读状态精确判断（3 是在念、4 是空闲）；没有争渡时它返回负一，
				// 这时改用 AnnounceTourText 按字数估出来的时刻，否则对 NVDA、讲述人等于没修。
				int speechState = ZdsrSpeech.GetState();
				bool stillSpeaking = (speechState == 3)
					|| (speechState < 0 && DateTime.Now < this._tourSpeakUntil);
				if (stillSpeaking && this._tourConfirmDefers < 80 && DateTime.Now < this._tourSpeakUntil.AddMilliseconds(1000)) // 乙-1：开场估时过一秒仍报在念视为滞后，直接确认首台
				{
					this._tourConfirmDefers++;
					this._tourConfirmAt = DateTime.Now.AddMilliseconds(250);
					return;
				}
				this.ConfirmTourStop();
				return;
			}
			if (DateTime.Now < this._tourDeadline)
			{
				return;
			}
			this.AdvanceTour("next");
		}

		/// <summary>
		/// 停台前复核：这个频率现在比底噪高多少。测得低于门槛就跳过。
		/// 读不到数（NaN）时按"在"处理——宁可多听一个，也不能因为一次没读到就把真台删了。
		/// </summary>
		private void ConfirmTourStop()
		{
			this._tourConfirmPending = false;
			if (!this._tourListening || this._tourIndex < 0 || this._tourIndex >= this._tourFrequencies.Length)
			{
				return;
			}
			long frequency = this._tourFrequencies[this._tourIndex];
			float stored = (this._tourIndex < this._tourLevels.Length) ? this._tourLevels[this._tourIndex] : float.NaN;
			float live = this.MeasureTourLiveDelta(frequency);
			// 两轮确认：连续两轮低于门槛才判死，第一次弱先留着听一轮。
			// 起因是 2026-11-29 夜间实测：9.83048 与 9.4004 兆赫第一轮都是 25 分贝，
			// 第二轮塌到 6 分贝就被删出列表，人工复听确认台还在——短波的深衰落本来就这样，
			// 一次读数就把台删了，等于用衰落判噪声。
			// 不需要额外记次数：stored 是上一轮的复核值（下面每轮都用 live 覆盖它），
			// 第一次判宽限时 live 那个低值就写进了 stored，第二轮 stored 自己也低，两轮齐了才删。
			bool weak = !float.IsNaN(live) && live < MainForm.WeakSignalDb;
			bool lastRoundWeak = !float.IsNaN(stored) && stored < MainForm.WeakSignalDb;
			bool gone = weak && lastRoundWeak;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("TOUR confirm index=" + (this._tourIndex + 1) + "/" + this._tourFrequencies.Length + " round=" + this._tourRound + " freq=" + frequency + " stored=" + MainForm.FormatDbForDiag(stored) + " live=" + MainForm.FormatDbForDiag(live) + " verdict=" + (gone ? "skip" : (weak ? "hold" : "stay")));
			}
			if (gone)
			{
				this._tourSilentSkips++;
				if (this._tourSilentSkips >= this._tourFrequencies.Length)
				{
					// 一整轮都静默了：再转下去只是一遍遍念"已消失"。
					this._accessibilityAnnouncer.Announce("这些台现在都没有信号了，停止巡听", false);
					this.StopListenTour(false, true, "silent");
					return;
				}
				// 播报交给 AdvanceTour：它才知道这一跳之后是换台还是换轮，
				// 换轮那句要和「已消失」合成一条，否则后一条会把前一条打断。
				this.AdvanceTour("silent");
				return;
			}
			this._tourSilentSkips = 0;
			// 复核值取代扫描值：播报和日志都用"刚才量到的"，不用几十秒前的快照。
			if (!float.IsNaN(live) && this._tourIndex < this._tourLevels.Length)
			{
				this._tourLevels[this._tourIndex] = live;
			}
			this._tourListened++;
			string stopText = this.BuildTourStopText(weak, stored);
			// 报名要念三四秒。截止时间若从这一刻起算，「每个停 10 秒」实际只听了 7 秒
			// （实测 stay 台间隔 10.49 秒，报名约 30 字、3.2 秒）。把这句的估时补上再起算。
			this._tourDeadline = DateTime.Now.AddSeconds(TourStaySeconds).AddMilliseconds(MainForm.EstimateSpeechMs(stopText));
			this.AnnounceTourText(stopText);
		}

		/// <summary>
		/// 现在这一刻，这个频率比底噪高多少分贝。同一帧里算，绝不跨帧相减。
		/// 中心刚搬到这个台上，它就在中心附近，取左右各一个点位里的最高值，
		/// 免得峰落在两个点位之间被读低。
		/// </summary>
		private float MeasureTourLiveDelta(long frequency)
		{
			if (this.spectrumAnalyzer == null || frequency <= 0L)
			{
				return float.NaN;
			}
			int bins = this.spectrumAnalyzer.SpectrumBinCount;
			double bandwidth = (double)this.spectrumAnalyzer.DisplayedBandwidth;
			if (bins <= 0 || bandwidth <= 0.0)
			{
				return float.NaN;
			}
			double binWidth = bandwidth / (double)bins;
			// 窗口左缘用「显示中心 − 半个显示带宽」现算，不能要求它大于 0：
			// 中波广播下半段（调在约 816 千赫以下时）窗口左缘会落到 0 赫兹以下，
			// 旧写法判 leftEdge<=0 就直接返回 NaN——1.8.51 实测 532.8 千赫
			// 两轮复核日志全是 live=NaN。频率本身为正、落进窗口即可。
			double leftEdge = (double)this.spectrumAnalyzer.DisplayCenterFrequency - bandwidth / 2.0;
			int bin = (int)Math.Round((frequency - leftEdge) / binWidth);
			if (bin < 0 || bin >= bins)
			{
				return float.NaN;
			}
			float noise = this.spectrumAnalyzer.GetNoiseFloorInDb();
			if (float.IsNaN(noise))
			{
				return float.NaN;
			}
			float best = float.NaN;
			for (int i = bin - 1; i <= bin + 1; i++)
			{
				if (i < 0 || i >= bins)
				{
					continue;
				}
				float level = this.spectrumAnalyzer.GetLevelInDb(i);
				if (float.IsNaN(level))
				{
					continue;
				}
				if (float.IsNaN(best) || level > best)
				{
					best = level;
				}
			}
			return float.IsNaN(best) ? float.NaN : (best - noise);
		}

		/// <summary>
		/// 停止巡听。reason 只用于日志与收尾说法：
		///   done（自然听完）  esc / key（用户按键停）  manual（用户调了频率）  band（用户切了波段）  scan（扫描阶段就停）
		/// restore 为真时连同频率与中心一起还原；为假时停在当前这个地方。
		/// </summary>
		private void StopListenTour(bool announce, bool restore, string reason)
		{
			if (!this._tourActive && !this._tourListening)
			{
				return;
			}
			int listened = this._tourListened;
			int total = this._tourFrequencies.Length;
			int index = this._tourIndex;
			int elapsed = (this._tourStartedAt > DateTime.MinValue) ? (int)(DateTime.Now - this._tourStartedAt).TotalSeconds : 0;
			string stoppedFrequency = (index >= 0 && index < this._tourFrequencies.Length) ? this._accessibilityAnnouncer.FormatFrequency(this._tourFrequencies[index]) : null;

			// 扫描阶段被外面停掉时，扫描定时器可能还在跑，先收掉，否则它接着跳频率。
			this._tourListening = false;
			if (this._scanActive)
			{
				this.AbandonScanStage();
			}
			this.DisposeTourTimer();

			if (restore)
			{
				this.RestoreTourOrigin();
			}
			else
			{
				// 停在当前台，声音照常放着，但静音状态要还给用户原来那样：
				// 他本来是静音进来的，出去之后声音一直开着就莫名其妙了。
				this._vfo.Muted = this._tourOriginMuted;
				this.UpdateMuteButton();
			}

			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("TOUR stop reason=" + reason + " listened=" + listened + " total=" + total + " index=" + (index + 1) + " elapsed=" + elapsed + " restored=" + (restore ? "1" : "0") + " loop=" + (this._tourLoop ? "1" : "0") + " band=" + this._activeBandIndex + " freq=" + this.Frequency + " center=" + ((this.spectrumAnalyzer != null) ? this.spectrumAnalyzer.CenterFrequency : 0L) + " muted=" + (this._vfo.Muted ? "1" : "0"));
			}

			this._tourActive = false;
			this._tourPending = false;
			this._tourFrequencies = new long[0];
			this._tourLevels = new float[0];
			this.RestoreTourWatch();

			if (!announce)
			{
				return;
			}
			StringBuilder stringBuilder = new StringBuilder();
			if (reason == "done")
			{
				stringBuilder.Append("巡听结束，听了 ").Append(listened).Append(" 个，用了 ").Append(MainForm.DescribeTourElapsed(elapsed));
			}
			else
			{
				stringBuilder.Append("已停止巡听");
				if (stoppedFrequency != null)
				{
					stringBuilder.Append("，停在第 ").Append(index + 1).Append(" 个，").Append(stoppedFrequency);
				}
			}
			this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
		}

		/// <summary>
		/// 按键入口：随时试听阶段生效，只吃裸空格与裸左方向键。
		/// 带修饰键的一概不碰 —— Ctrl+Shift+左是步进档位，Shift+方向键是精调，
		/// 巡听把它们吃掉的话，边听边微调这件最常用的事就废了。
		/// </summary>
		private bool HandleTourKey(Keys key, bool ctrl, bool shift, bool alt)
		{
			if (!this._tourListening)
			{
				return false;
			}
			if (ctrl || shift || alt)
			{
				return false;
			}
			// 列表与读屏区把空格当"调到此处"、把左右键当翻页，这里必须让开。
			// 定时器会在下一拍把巡听停掉，两者不会长期并存。
			if (this._signalListActive || this._recordingListActive || this._favoriteListActive
				|| this._spectrumReaderActive || this._waterfallReaderActive)
			{
				return false;
			}
			if (key == Keys.Space)
			{
				this.AdvanceTour("skip");
				return true;
			}
			if (key == Keys.Left)
			{
				this.TourPrevious();
				return true;
			}
			return false;
		}

		/// <summary>会话状态清空，不播报、不动频率。扫描阶段被外面停掉（Escape、波段变化）时也走这里。</summary>
		private void AbortTourState(bool restoreWatch)
		{
			this._tourActive = false;
			this._tourPending = false;
			this._tourListening = false;
			this._tourConfirmPending = false;
			this._tourSilentSkips = 0;
			this.DisposeTourTimer();
			this._tourFrequencies = new long[0];
			this._tourLevels = new float[0];
			if (restoreWatch)
			{
				this.RestoreTourWatch();
			}
		}

		/// <summary>
		/// 守听该还回去。只在进来时确实关过才还（_tourOriginWatchMode 大于零），
		/// 本来就没开的不去碰 —— 把没开的说成"恢复"会让人以为守听自己开了。
		/// </summary>
		private void RestoreTourWatch()
		{
			if (this._tourOriginWatchMode > 0)
			{
				this._watchMode = this._tourOriginWatchMode;
				this._tourOriginWatchMode = -1;
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("TOUR watch resume mode=" + this._watchMode);
				}
			}
		}

		/// <summary>
		/// 还原开始巡听前的位置。顺序与扫描一致：先中心（setVFO 传 false，不动 VFO），再 VFO，
		/// 全程抑制波段约束，否则跨段钳位会把人拉回段下限。
		/// </summary>
		private void RestoreTourOrigin()
		{
			bool suppressBandConstraint = this._suppressBandConstraint;
			this._suppressBandConstraint = true;
			try
			{
				if (this._tourOriginCenter > 0L && this.spectrumAnalyzer != null)
				{
					this.UpdateCenterFrequency(this._tourOriginCenter, false, false);
				}
				if (this._tourOriginFrequency > 0L)
				{
					this.SetFrequency(this._tourOriginFrequency, false);
				}
			}
			finally
			{
				this._suppressBandConstraint = suppressBandConstraint;
			}
			this._vfo.Muted = this._tourOriginMuted;
			this.UpdateMuteButton();
		}

		private void EnsureTourTimer()
		{
			if (this._tourTimer != null)
			{
				return;
			}
			this._tourTimer = new Timer();
			this._tourTimer.Interval = TourTickMs;
			this._tourTimer.Tick += this.TourTimerTick;
			this._tourTimer.Start();
		}

		private void DisposeTourTimer()
		{
			if (this._tourTimer == null)
			{
				return;
			}
			this._tourTimer.Stop();
			this._tourTimer.Tick -= this.TourTimerTick;
			this._tourTimer.Dispose();
			this._tourTimer = null;
		}

		/// <summary>
		/// 开场。要说三件事：有几个、每个停多久、一共大概多久，然后给三个键。
		/// 一共多久必须念：每个停留秒数乘信号数，一个二十多个信号的波段也要四分钟上下，
		/// 不说清，人听到一半以为程序卡住了。
		/// </summary>
		private string BuildTourStartText()
		{
			int count = this._tourFrequencies.Length;
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("发现 ").Append(count).Append(" 个信号");
			// 「每个停几秒」是固定值，第一次说清就够；每次都念一遍等于每次都多占一秒耳朵。
			string stayText = this.OnceHint("tour-stay", "，每个停 " + TourStaySeconds + " 秒");
			if (stayText != null)
			{
				stringBuilder.Append(stayText);
			}
			stringBuilder.Append("，一共 ");
			stringBuilder.Append(MainForm.DescribeTourElapsed(count * (TourStaySeconds + TourAnnounceSeconds)));
			if (this._tourLoop)
			{
				stringBuilder.Append("，循环巡听");
			}
			// 三个键的说明同样只念一次：反复巡听的人早记住了，每遍都念等于每遍都把第一个台盖掉两秒。
			stringBuilder.Append(this.OnceHint("tour-keys", "。空格跳到下一个，左方向键回上一个，Escape 停止"));
			return stringBuilder.ToString();
		}

		/// <summary>停下时说这一句：共几个（仅第一遍）、频率、判语；宽限轮只念现在与刚才两个数，不念第几个。</summary>
		private string BuildTourStopText(bool holdForOneMoreRound = false, float previousLevel = float.NaN)
		{
			StringBuilder stringBuilder = new StringBuilder();
			// 总数第一次说一遍就够。二十个台的波段，每停一次都念「共 20 个」等于多念二十遍。
			// key 带上数量：换个台数不同的波段，总数要重新说一遍。
			string totalText = this.OnceHint("tour-total-" + this._tourFrequencies.Length, "共 " + this._tourFrequencies.Length + " 个");
			if (totalText != null)
			{
				stringBuilder.Append(totalText);
			}
			if (stringBuilder.Length > 0)
			{
				stringBuilder.Append('，');
			}
			stringBuilder.Append(this._accessibilityAnnouncer.FormatFrequency(this._tourFrequencies[this._tourIndex]));
			float level = (this._tourIndex < this._tourLevels.Length) ? this._tourLevels[this._tourIndex] : float.NaN;
			if (!float.IsNaN(level))
			{
				if (!holdForOneMoreRound)
				{
					// 停台本身就是在说「有信号」，再念「高出底噪 X 分贝」跟判语重复；
					// 只留分级判语（强信号/底噪），精确分贝要查时按 F2。
					string verdict = this.DescribeDeltaLevel(level);
					if (verdict != null && verdict != "信号")
					{
						stringBuilder.Append('，').Append(verdict);
					}
				}
				else
				{
					// 宽限轮只摆读数：现在多弱、刚才多强，两个数一对比就分得出衰落还是噪声。
					stringBuilder.Append('，').Append("现在 ").Append(MainForm.FormatDecibels(level));
				}
			}
			if (holdForOneMoreRound && !float.IsNaN(previousLevel))
			{
				stringBuilder.Append("，刚才 ").Append(MainForm.FormatDecibels(previousLevel));
			}
			// 巡听也要说「峰值顶到显示上限」：扫出的首台是整轮最强的一个，
			// 这一句跟着它念，只占首台这一次，后续停台一个字不加（P6 判据 2 看的是第二个台起）。
			// key 带波段号：换到另一个同样过载的波段时，值得再提醒一次。
			// 判据是 DescribeScanSaturation()，与 F9 扫描收摊那一路同一份计数、同一句话。
			if (this._tourRound == 1 && this._tourIndex == 0)
			{
				string saturation = this.DescribeScanSaturation();
				if (saturation != null)
				{
					string saturationHint = this.OnceHint("tour-sat-" + this._activeBandIndex, "。" + saturation);
					if (saturationHint != null)
					{
						stringBuilder.Append(saturationHint);
					}
				}
			}
			return stringBuilder.ToString();
		}

		/// <summary>时长说成人话：不到一分钟按秒，超过按"几分几秒"。不四舍五入到分钟，十秒的零头也要说。</summary>
		private static string DescribeTourElapsed(int seconds)
		{
			if (seconds < 0)
			{
				seconds = 0;
			}
			if (seconds < 60)
			{
				return seconds + " 秒";
			}
			int minutes = seconds / 60;
			int rest = seconds % 60;
			if (rest == 0)
			{
				return minutes + " 分钟";
			}
			return minutes + " 分 " + rest + " 秒";
		}
	}
}
