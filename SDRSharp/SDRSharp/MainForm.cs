using Properties;
using SDRSharp.CollapsiblePanel;
using SDRSharp.Common;
using SDRSharp.FrequencyEdit;
using SDRSharp.FrontEnds.Airspy;
using SDRSharp.FrontEnds.AirspyHF;
using SDRSharp.FrontEnds.SpyServer;
using SDRSharp.PanView;
//using SDRSharp.Properties;
using SDRSharp.Radio;
using SDRSharp.Radio.PortAudio;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Configuration;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace SDRSharp
{
	public partial class MainForm : Form, ISharpControl, INotifyPropertyChanged
	{
		private class IQCorrectionProcessor : IIQProcessor, IStreamProcessor, IBaseProcessor
		{
			private readonly IQBalancer _iqBalancer = new IQBalancer();

			public double SampleRate
			{
				set
				{
				}
			}

			public bool Enabled
			{
				get
				{
					return true;
				}
				set
				{
				}
			}

			public IQBalancer Engine
			{
				get
				{
					return this._iqBalancer;
				}
			}

			public unsafe void Process(Complex* buffer, int length)
			{
				this._iqBalancer.Process(buffer, length);
			}
		}

		private enum FrequencyInitType
		{
			None,
			Vfo,
			Device
		}

		private IContainer components;

		private Button playStopButton;

		private OpenFileDialog openDlg;

		private CheckBox agcCheckBox;

		private Label label4;

		private NumericUpDown agcThresholdNumericUpDown;

		private SpectrumAnalyzer spectrumAnalyzer;

		private Waterfall waterfall;

		private Label label10;

		private NumericUpDown agcDecayNumericUpDown;

		private Label label12;

		private ComboBox outputDeviceComboBox;

		private Label label11;

		private ComboBox inputDeviceComboBox;

		private Label label13;

		private ComboBox sampleRateComboBox;

		private Label label7;

		private ComboBox viewComboBox;

		private Label label8;

		private ComboBox fftWindowComboBox;

		private System.Windows.Forms.Timer iqTimer;

		private Button gradientButton;

		private Label label14;

		private TrackBar fftContrastTrackBar;

		private TrackBar fftZoomTrackBar;

		private Label label19;

		private Label label20;

		private Label label21;

		private ComboBox fftResolutionComboBox;

		private NumericUpDown agcSlopeNumericUpDown;

		private Label label22;

		private RadioButton nfmRadioButton;

		private RadioButton rawRadioButton;

		private RadioButton cwRadioButton;

		private RadioButton amRadioButton;

		private RadioButton dsbRadioButton;

		private RadioButton wfmRadioButton;

		private Button configureSourceButton;

		private RadioButton lsbRadioButton;

		private Label label18;

		private RadioButton usbRadioButton;

		private ComboBox stepSizeComboBox;

		private MainForm.BandwidthNumericUpDown filterBandwidthNumericUpDown;

		private Label label1;

		private NumericUpDown squelchNumericUpDown;

		private NumericUpDown filterOrderNumericUpDown;

		private Label label16;

		private Label label5;

		private ComboBox iqSourceComboBox;

		private ComboBox filterTypeComboBox;

		private CheckBox swapIQCheckBox;

		private CheckBox correctIQCheckBox;

		private SDRSharp.CollapsiblePanel.CollapsiblePanel radioCollapsiblePanel;

		private SDRSharp.CollapsiblePanel.CollapsiblePanel audioCollapsiblePanel;

		private SDRSharp.CollapsiblePanel.CollapsiblePanel agcCollapsiblePanel;

		private CheckBox agcUseHangCheckBox;

		private SDRSharp.CollapsiblePanel.CollapsiblePanel fftCollapsiblePanel;

		private NumericUpDown latencyNumericUpDown;

		private Label label6;

		private Label label15;

		private NumericUpDown cwShiftNumericUpDown;

		private Panel controlPanel;

		private Label label25;

		private Label label26;

		private Label label24;

		private Label label23;

		private TrackBar wDecayTrackBar;

		private TrackBar wAttackTrackBar;

		private TrackBar sDecayTrackBar;

		private TrackBar sAttackTrackBar;

		private CheckBox snapFrequencyCheckBox;

		private TrackBar audioGainTrackBar;

		private CheckBox fmStereoCheckBox;

		private CheckBox filterAudioCheckBox;

		private CheckBox useSquelchCheckBox;

		private CheckBox frequencyShiftCheckBox;

		private NumericUpDown frequencyShiftNumericUpDown;

		private CheckBox markPeaksCheckBox;

		private CheckBox useTimestampsCheckBox;

		private Label label17;

		private TrackBar fftSpeedTrackBar;

		private GroupBox groupBox1;

		private TrackBar fftOffsetTrackBar;

		private TrackBar fftRangeTrackBar;

		private Label label28;

		private GroupBox smoothingGroupBox;

		private Panel scrollPanel;

		private SDRSharp.FrequencyEdit.FrequencyEdit vfoFrequencyEdit;

		private CheckBox unityGainCheckBox;

		private TableLayoutPanel rightTableLayoutPanel;

		private TableLayoutPanel settingsTableLayoutPanel;

		private Panel centerPanel;

		private TableLayoutPanel leftPluginPanel;

		private TableLayoutPanel rightPluginPanel;

		private Splitter rightSplitter;

		private Splitter leftSplitter;

		private Panel spectrumPanel;

		private Splitter spectrumSplitter;

		private TableLayoutPanel radioTableLayoutPanel;

		private TableLayoutPanel tableLayoutPanel1;

		private TableLayoutPanel tableLayoutPanel2;

		private TableLayoutPanel tableLayoutPanel3;

		private TableLayoutPanel tableLayoutPanel5;

		private TableLayoutPanel tableLayoutPanel4;

		private Button muteButton;

		private Splitter bottomSplitter;

		private TableLayoutPanel bottomPluginPanel;

		private Splitter topSplitter;

		private TableLayoutPanel topPluginPanel;

		private SDRSharp.CollapsiblePanel.CollapsiblePanel sourceCollapsiblePanel;

		private TableLayoutPanel sourceTableLayoutPanel;

		private TableLayoutPanel tableLayoutPanel7;

		private Button toggleMenuButton;

		private Panel menuSpacerPanel;

		private Label label2;

		private CheckBox lockCarrierCheckBox;

		private CheckBox useAntiFadingCheckBox;

		private Button tuningStyleButton;

		private Label label3;

		private ComboBox spectrumStyleComboBox;

		private PictureBox logoPictureBox;

		// 版本号只取前三段：AssemblyVersion 在元数据里固定四个字段，写成三段会被补成
		// 三段加 ".0"，ToString() 直接拼出来就会多一个 ".0" 尾巴，因此这里用 ToString(3)。
		private static readonly string _baseTitle = "SDR# v" + Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

		private static readonly int[] _defaultNFMState = new int[12]
		{
			12500,
			1000,
			3,
			30,
			1,
			1000,
			1,
			12,
			0,
			1,
			0,
			0
		};

		private static readonly int[] _defaultWFMState = new int[12]
		{
			200000,
			250,
			3,
			50,
			0,
			1000,
			1,
			11,
			0,
			1,
			0,
			0
		};

		private static readonly int[] _defaultAMState = new int[12]
		{
			9000,
			1000,
			3,
			50,
			0,
			1000,
			1,
			10,
			0,
			1,
			1,
			1
		};

		private static readonly int[] _defaultSSBState = new int[12]
		{
			2700,
			1000,
			3,
			50,
			0,
			1000,
			1,
			2,
			0,
			1,
			0,
			0
		};

		private static readonly int[] _defaultDSBState = new int[12]
		{
			6000,
			1000,
			3,
			50,
			0,
			1000,
			1,
			2,
			0,
			1,
			0,
			0
		};

		private static readonly int[] _defaultCWState = new int[12]
		{
			500,
			1000,
			3,
			50,
			0,
			700,
			1,
			2,
			0,
			1,
			0,
			0
		};

		private static readonly int[] _defaultRAWState = new int[12]
		{
			10000,
			1000,
			3,
			50,
			0,
			1000,
			1,
			4,
			1,
			0,
			0,
			0
		};

		// R820T2 调谐器只覆盖 24 到 1766 兆赫，低于这条线必须走直接采样（调谐器被旁路）。
		// 插件里同一个阈值是 RtlSdrControllerDialog.AutomaticQuadratureThresholdHz，
		// 两处必须一致，否则念出来的采样模式和设备实际用的会错开。
		private const long RtlDirectSamplingThresholdHz = 24000000L;

		private WindowType _fftWindowType;

		private IFrontendController _frontendController;

		private readonly Dictionary<string, IFrontendController> _frontendControllers = new Dictionary<string, IFrontendController>();

		private readonly List<IFrontendController> _builtinControllers = new List<IFrontendController>();

		private readonly IQCorrectionProcessor _iqBalancerProcessor = new IQCorrectionProcessor();

		private readonly Vfo _vfo;

		private readonly HookManager _hookManager;

		private readonly StreamControl _streamControl;

		private readonly ComplexFifoStream _fftStream = new ComplexFifoStream(BlockMode.BlockingRead);

		private readonly SharpEvent _fftEvent = new SharpEvent(false);

		private readonly ReaderWriterLock _fftResolutionLock = new ReaderWriterLock();

		private FloatCircularBuffer _fftFrames;

		private UnsafeBuffer _iqBuffer;

		private unsafe Complex* _iqPtr;

		private UnsafeBuffer _fftBuffer;

		private unsafe Complex* _fftPtr;

		private UnsafeBuffer _fftWindow;

		private unsafe float* _fftWindowPtr;

		private UnsafeBuffer _fftSpectrum;

		private unsafe float* _fftSpectrumPtr;

		private unsafe float* _fftDisplayPtr;

		private int _fftDisplaySize;

		private UnsafeBuffer _scaledFFTSpectrum;

		private unsafe byte* _scaledFFTSpectrumPtr;

		private System.Windows.Forms.Timer _waterfallTimer;

		private System.Windows.Forms.Timer _spectrumAnalyzerTimer;

		private long _centerFrequency;

		private long _frequencySet;

		private long _frequencyShift;

		private int _fftFramesCount;

		private int _fftcorrectionFPS;

		private float _fftAverageFPS;

		private DateTime _lastFFTTick;

		private int _inputBufferLength;

		private int _fftBins;

		private int _stepSize;

		private int _usableSpectrumWidth;

		private volatile bool _fftIsRunning;

		private bool _changingStickySpot;

		private bool _changingCenterSpot;

		private bool _changingSampleRate;

		private bool _configuringSnap;

		private bool _configuringSquelch;

		/// <summary>
		/// 收藏电台，按频率升序。只通过快捷键操作，不在面板上显示。
		/// 配置键 favoriteStations 里以逗号分隔保存，每项形如
		/// "97100000:WFM:200000|0|1|30|1|0|1|0|0|0|0|0"，即频率、模式、设置快照。
		/// </summary>
		private readonly List<MainForm.FavoriteStation> _favoriteStations = new List<MainForm.FavoriteStation>();

		private const string FavoriteStationsSettingKey = "favoriteStations";

		// 状态播报的详略档：A11y.StatusDetail 写 brief 走简版，缺省或其它值一律走详版。
		// Ctrl+Shift+1 切换并立即写回配置；详版是默认，保证原来的 F2 一个字不变。
		private const string StatusDetailSettingKey = "A11y.StatusDetail";

		private bool _statusDetailBrief;

		/// <summary>
		/// 每个隐藏波段保存自己的解调模式和完整参数快照。
		/// 与按解调模式共享的 _modeStates 分开，避免在 2 米波段调整 NFM 后
		/// 切到 70 厘米或其他 NFM 波段时继承同一份参数。
		/// </summary>
		private const string BandStatesSettingKey = "bandStates";

		/// <summary>
		/// 一条收藏记录：频率（赫兹）加收藏时的解调模式和该模式下的全部设置。
		/// 只记频率是不够的：同一个频点用 FM 能出声，切到 AM 或 CW 就是一片噪声，
		/// 盲人用户看不到模式指示灯，跳过去只会以为这里没信号；带宽、静噪这些
		/// 也一样，宽窄差一倍就听不出内容，所以整份设置（GetModeState 的全部字段）都存下来。
		/// HasMode 为假表示这条记录是旧格式（只有频率），跳转时不动当前模式；
		/// State 为 null 表示没有设置快照，只按模式默认状态处理。
		/// </summary>
		private struct FavoriteStation
		{
			public long Frequency;

			public DetectorType Mode;

			public bool HasMode;

			public int[] State;

			/// <summary>
			/// 台名与备注，存在收藏文件的第 4 段。空字符串表示没起名。
			/// 名字只是标签，不参与匹配：频率依旧是唯一键，改名不会变成另一条收藏。
			/// </summary>
			public string Name;
		}

		/// <summary>
		/// 旧版模式快照长度。配置升级时仍要能读取这 12 项，新增参数使用默认值补齐。
		/// </summary>
		private const int LegacyModeStateLength = 12;

		/// <summary>
		/// 一条收藏或波段模式快照的完整长度，必须和 GetModeState 返回的数组长度一致。
		/// 新增字段只能追加到末尾，保证旧收藏、旧波段配置可迁移。
		/// 第 19 项（下标 18）是频偏校正：它和带宽、静噪一样按波段按模式各记一份，
		/// 不再全机共用一个值——直采段和上变频段的晶振偏差本来就不是一个数。
		/// </summary>
		private const int FavoriteStateLength = 19;

		/// <summary>台名长度上限。按字符计，一个汉字算一个。</summary>
		private const int FavoriteNameMaxLength = 40;

		/// <summary>
		/// 隐藏波段预设：只记录范围和解调模式，不记录固定频率、固定带宽或其他参数。
		/// 频率越界时由活动波段回到范围下限；带宽范围只约束该波段自己的原生解调模式，
		/// 用户切到其他模式时使用目标模式自己的合法带宽和独立参数。
		/// </summary>
		private struct BandPreset
		{
			public string Name;

			public long MinimumFrequency;

			public long MaximumFrequency;

			public DetectorType Mode;

			public int MinimumBandwidth;

			public int MaximumBandwidth;
		}

		private sealed class BandRuntimeState
		{
			public DetectorType ActiveMode;

			public readonly Dictionary<DetectorType, int[]> ModeStates = new Dictionary<DetectorType, int[]>();

			public BandRuntimeState(DetectorType mode)
			{
				this.ActiveMode = mode;
			}
		}

		// 适合 RTL2838/R820T 的常用接收范围。低于 24 MHz 的条目仍经过现有
		// RTL 直采自动切换路径，实际灵敏度取决于天线和硬件版本。
		private static readonly MainForm.BandPreset[] _bandPresets = new MainForm.BandPreset[]
		{
			new MainForm.BandPreset { Name = "中波广播", MinimumFrequency = 526500L, MaximumFrequency = 1606500L, Mode = DetectorType.AM, MinimumBandwidth = 4500, MaximumBandwidth = 9000 },
			new MainForm.BandPreset { Name = "业余160米", MinimumFrequency = 1800000L, MaximumFrequency = 2000000L, Mode = DetectorType.LSB, MinimumBandwidth = 2400, MaximumBandwidth = 3000 },
			new MainForm.BandPreset { Name = "短波120米", MinimumFrequency = 2300000L, MaximumFrequency = 2495000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "短波90米", MinimumFrequency = 3200000L, MaximumFrequency = 3400000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "业余80米", MinimumFrequency = 3500000L, MaximumFrequency = 3900000L, Mode = DetectorType.LSB, MinimumBandwidth = 2400, MaximumBandwidth = 3000 },
			new MainForm.BandPreset { Name = "短波75米", MinimumFrequency = 3900000L, MaximumFrequency = 4000000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "短波60米", MinimumFrequency = 4750000L, MaximumFrequency = 5060000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "短波49米", MinimumFrequency = 5900000L, MaximumFrequency = 6200000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "业余40米", MinimumFrequency = 7000000L, MaximumFrequency = 7200000L, Mode = DetectorType.LSB, MinimumBandwidth = 2400, MaximumBandwidth = 3000 },
			new MainForm.BandPreset { Name = "短波41米", MinimumFrequency = 7100000L, MaximumFrequency = 7350000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "短波31米", MinimumFrequency = 9400000L, MaximumFrequency = 9900000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "业余30米", MinimumFrequency = 10100000L, MaximumFrequency = 10150000L, Mode = DetectorType.CW, MinimumBandwidth = 500, MaximumBandwidth = 1000 },
			new MainForm.BandPreset { Name = "短波25米", MinimumFrequency = 11600000L, MaximumFrequency = 12100000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "短波21/22米", MinimumFrequency = 13570000L, MaximumFrequency = 13870000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "业余20米", MinimumFrequency = 14000000L, MaximumFrequency = 14350000L, Mode = DetectorType.USB, MinimumBandwidth = 2400, MaximumBandwidth = 3000 },
			new MainForm.BandPreset { Name = "短波19米", MinimumFrequency = 15100000L, MaximumFrequency = 15800000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "短波16米", MinimumFrequency = 17480000L, MaximumFrequency = 17900000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "业余17米", MinimumFrequency = 18068000L, MaximumFrequency = 18168000L, Mode = DetectorType.USB, MinimumBandwidth = 2400, MaximumBandwidth = 3000 },
			new MainForm.BandPreset { Name = "短波15米", MinimumFrequency = 18900000L, MaximumFrequency = 19020000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "业余15米", MinimumFrequency = 21000000L, MaximumFrequency = 21450000L, Mode = DetectorType.USB, MinimumBandwidth = 2400, MaximumBandwidth = 3000 },
			new MainForm.BandPreset { Name = "短波13米", MinimumFrequency = 21450000L, MaximumFrequency = 21850000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "业余12米", MinimumFrequency = 24890000L, MaximumFrequency = 24990000L, Mode = DetectorType.USB, MinimumBandwidth = 2400, MaximumBandwidth = 3000 },
			new MainForm.BandPreset { Name = "短波11米", MinimumFrequency = 25670000L, MaximumFrequency = 26100000L, Mode = DetectorType.AM, MinimumBandwidth = 3000, MaximumBandwidth = 6000 },
			new MainForm.BandPreset { Name = "业余10米", MinimumFrequency = 28000000L, MaximumFrequency = 29700000L, Mode = DetectorType.USB, MinimumBandwidth = 2400, MaximumBandwidth = 3000 },
			new MainForm.BandPreset { Name = "业余6米", MinimumFrequency = 50000000L, MaximumFrequency = 54000000L, Mode = DetectorType.NFM, MinimumBandwidth = 10000, MaximumBandwidth = 25000 },
			new MainForm.BandPreset { Name = "调频广播", MinimumFrequency = 87000000L, MaximumFrequency = 108000000L, Mode = DetectorType.WFM, MinimumBandwidth = 150000, MaximumBandwidth = 250000 },
			new MainForm.BandPreset { Name = "航空导航 VOR/ILS", MinimumFrequency = 108000000L, MaximumFrequency = 117975000L, Mode = DetectorType.AM, MinimumBandwidth = 6000, MaximumBandwidth = 12000 },
			new MainForm.BandPreset { Name = "航空通信", MinimumFrequency = 118000000L, MaximumFrequency = 136975000L, Mode = DetectorType.AM, MinimumBandwidth = 8000, MaximumBandwidth = 25000 },
			new MainForm.BandPreset { Name = "业余2米", MinimumFrequency = 144000000L, MaximumFrequency = 148000000L, Mode = DetectorType.NFM, MinimumBandwidth = 10000, MaximumBandwidth = 25000 },
			new MainForm.BandPreset { Name = "海事 VHF", MinimumFrequency = 156000000L, MaximumFrequency = 163000000L, Mode = DetectorType.NFM, MinimumBandwidth = 10000, MaximumBandwidth = 25000 },
			new MainForm.BandPreset { Name = "业余70厘米", MinimumFrequency = 430000000L, MaximumFrequency = 440000000L, Mode = DetectorType.NFM, MinimumBandwidth = 10000, MaximumBandwidth = 25000 },
			new MainForm.BandPreset { Name = "业余23厘米", MinimumFrequency = 1240000000L, MaximumFrequency = 1300000000L, Mode = DetectorType.NFM, MinimumBandwidth = 10000, MaximumBandwidth = 25000 }
		};

		private int _activeBandIndex = -1;

		private readonly Dictionary<int, MainForm.BandRuntimeState> _bandRuntimeStates = new Dictionary<int, MainForm.BandRuntimeState>();

		/// <summary>
		/// 波段切换期间，模式单选事件要从目标波段自己的快照恢复参数，
		/// 不能回读按解调模式共享的 _modeStates。
		/// </summary>
		private int _bandStateApplicationIndex = -1;

		private int[] _bandStateApplicationState;

		/// <summary>波段切换期间暂时屏蔽旧波段范围，避免旧范围钳住目标模式的状态。</summary>
		private bool _suppressBandConstraint;

		/// <summary>
		/// 波段切换内部的模式切换不要各自排队压实带宽；
		/// 由 ApplyBandPreset 统一排队，避免旧回调覆盖新波段。
		/// </summary>
		private bool _suppressModeBandwidthEnforce;

		private int _bandTransitionVersion;

		/// <summary>模式或波段的带宽压实版本；只允许最后一次排队操作生效。</summary>
		private int _modeBandwidthVersion;

		private bool _terminated;

		private string _waveFile;

		private Point _lastLocation;

		private Size _lastSize;

		private string _lastSourceName;

		private bool _initializing;

		private bool _applyingModeState;

		private bool _bandwidthUserAdjusted;

		/// <summary>
		/// 撞墙播报闭锁窗口。按住快捷键时 Windows 每 30 毫秒重复触发一次：带宽和静噪走的是
		/// 防抖首沿策略，仍会每 250 毫秒念一遍同一个数；音量和音调每次都念，更密。
		/// 同一个 key（参数名 + 方向 + 边界值）在这个窗口内重复撞墙只念一次。
		/// </summary>
		private const int WallAnnounceRepeatMs = 800;
		private string _wallAnnounceKey;
		private DateTime _wallAnnounceAt;

		/// <summary>
		/// 撞墙播报是否应当被抑制。返回 true 时调用方直接返回，既不播报也不排队。
		/// wallKey 必须带参数名，避免不同参数共用闭锁互相压制。
		/// </summary>
		private bool SuppressRepeatedWallAnnouncement(string wallKey)
		{
			bool repeated = (this._wallAnnounceKey == wallKey)
				&& ((DateTime.Now - this._wallAnnounceAt).TotalMilliseconds < (double)MainForm.WallAnnounceRepeatMs);
			this._wallAnnounceKey = wallKey;
			this._wallAnnounceAt = DateTime.Now;
			return repeated;
		}

		/// <summary>
		/// 键盘切模式的播报推迟到本轮消息处理完、带宽压实之后再发。
		/// 同步路径上 NumericUpDown 可能被旧值回写一次，抢在压实前播报就会念出错误带宽。
		/// </summary>
		private bool _deferModeAnnounce;

		private bool _deferModeAnnounceChanged;

		/// <summary>
		/// 切模式时收紧带宽上限会让 NumericUpDown 自动把当前宽带值钳下来，
		/// 那是一次假变更（真正目标值随后由 SetModeState 写入），
		/// 这里屏蔽它向 VFO / 瀑布 / 频谱的传播，避免瞬态错误带宽。
		/// </summary>
		private bool _suppressBandwidthSync;

		/// <summary>
		/// 模式切换时把配置写入合并到当前 UI 事件之后，避免磁盘写入阻塞切换和播报。
		/// 回调执行时读取当前 _vfo.DetectorType，连续切换只保存最终模式。
		/// </summary>
		private bool _detectorTypeSaveQueued;

		private int _oldTopSplitterPosition = 200;

		private int _oldBottomSplitterPosition = 200;

		private int _oldLeftSplitterPosition = 200;

		private int _oldRightSplitterPosition = 200;

		private int _sourcePanelHeight;

		private int _ifOffset;

		/// <summary>
		/// F3/F4 的自动重复节流：同方向两次调整至少间隔 VolumeRepeatGuardMs 毫秒。
		/// 没有这道闸门时，按住不放会按系统重复速率连发（约 30 次/秒），
		/// 一两秒就把音量冲到上限 60 分贝（增益 10 的 6 次方倍），弱信号随之严重削波，
		/// 听感反而变小变糊；松开后再按减小键才恢复正常，于是表现为"越大越小"。
		/// </summary>
		private int _volumeRepeatTick;

		/// <summary>
		/// 音频增益链路是否已就绪。构造顺序是 InitializeComponent -> InitializeGUI -> InitializeAccessibility，
		/// 播报器 _accessibilityAnnouncer 要到 InitializeAccessibility 才创建。而 InitializeGUI 里设置
		/// DetectorType 会触发单选按钮的 CheckedChanged，一路进到增益重算。此时若直接访问播报器，
		/// 构造函数就会抛空引用，表现为双击后程序一闪即退。这道闸门让初始化期间的重算一律跳过，
		/// 等 InitializeAccessibility 结束时再补一次真实应用。
		/// </summary>
		private bool _audioGainPipelineReady;

		private int _volumeRepeatKey;

		private const int VolumeRepeatGuardMs = 120;

		/// <summary>
		/// CW 音调按键一次的步长，同时也是合法值的吸附粒度。
		/// </summary>
		private const int CwToneStepHz = 50;

		/// <summary>
		/// CW 音调绝对值的最小值。取 0 会让音频带通滤波器退化成全零系数：
		/// Init(BandPass, 0, Q) 里 num2 = sin(0) / (2Q) = 0，b0、b1、b2 全部为零，输出恒为 0；
		/// 若音频滤波是关的，BFO 停在零频、信号变成纯直流，又会被声卡交流耦合滤掉。
		/// 两条路都是彻底静音，而且界面上看不出任何原因。50 赫已到人耳可辨的边缘，
		/// 再低对抄收没有意义，所以正负两侧各留 50 赫的死区，任何输入都进不去。
		/// </summary>
		private const int CwToneMinimumAbsHz = 50;

		/// <summary>CW 音调绝对值的上限，与屏幕上数字框的 2000 一致。</summary>
		private const int CwToneMaximumAbsHz = 2000;

		/// <summary>
		/// CW 音调的自动重复节流。改音调会让 VFO 置 _needConfigure、下一帧重建 FIR
		/// 与音频带通，按住不放连续触发会听成一串断续，所以与音量同样的 120 毫秒闸门。
		/// </summary>
		private int _cwToneRepeatTick;

		private int _cwToneRepeatKey;

		private const int CwToneRepeatGuardMs = 120;

		private float _usableSpectrumRatio = 0.9f;

		private TuningStyle _tuningStyle;

		private bool _tuningStyleFreezed;

		private float _tuningLimit = (float)Math.Min(0.5, Utils.GetDoubleSetting("tuningLimit", 0.4));

		private readonly ToolTip _tooltip = new ToolTip();

		private readonly float _fftOffset = (float)Utils.GetDoubleSetting("fftOffset", -40.0);

		private readonly int _minOutputSampleRate = Utils.GetIntSetting("minOutputSampleRate", 24000);

		private readonly Dictionary<string, ISharpPlugin> _sharpPlugins = new Dictionary<string, ISharpPlugin>();

		private readonly Dictionary<DetectorType, int[]> _modeStates = new Dictionary<DetectorType, int[]>();

		private SharpControlProxy _sharpControlProxy;

		public DetectorType DetectorType
		{
			get
			{
				return this._vfo.DetectorType;
			}
			set
			{
				switch (value)
				{
				case DetectorType.AM:
					this.amRadioButton.Checked = true;
					break;
				case DetectorType.CW:
					this.cwRadioButton.Checked = true;
					break;
				case DetectorType.DSB:
					this.dsbRadioButton.Checked = true;
					break;
				case DetectorType.LSB:
					this.lsbRadioButton.Checked = true;
					break;
				case DetectorType.USB:
					this.usbRadioButton.Checked = true;
					break;
				case DetectorType.NFM:
					this.nfmRadioButton.Checked = true;
					break;
				case DetectorType.WFM:
					this.wfmRadioButton.Checked = true;
					break;
				case DetectorType.RAW:
					this.rawRadioButton.Checked = true;
					break;
				}
			}
		}

		private static int ClampControlValue(NumericUpDown control, int value)
		{
			if (control == null)
			{
				return value;
			}
			int minimum = (int)control.Minimum;
			int maximum = (int)control.Maximum;
			return Math.Max(minimum, Math.Min(maximum, value));
		}

		public WindowType FilterType
		{
			get
			{
				return (WindowType)(this.filterTypeComboBox.SelectedIndex + 1);
			}
			set
			{
				int index = (int)value - 1;
				int lastIndex = this.filterTypeComboBox.Items.Count - 1;
				if (index < -1)
				{
					index = -1;
				}
				else if (index > lastIndex)
				{
					index = lastIndex;
				}
				this.filterTypeComboBox.SelectedIndex = index;
			}
		}

		public bool IsPlaying
		{
			get
			{
				return this._streamControl.IsPlaying;
			}
		}

		public long Frequency
		{
			get
			{
				return this.vfoFrequencyEdit.Frequency;
			}
			set
			{
				this.SetFrequency(value, false);
			}
		}

		public long CenterFrequency
		{
			get
			{
				return this._centerFrequency;
			}
			set
			{
				if (this._frontendController == null)
				{
					throw new ApplicationException("Cannot set the center frequency when no front end is connected");
				}
				this.SetCenterFrequency(value);
			}
		}

		public long FrequencyShift
		{
			get
			{
				return (long)this.frequencyShiftNumericUpDown.Value;
			}
			set
			{
				this.frequencyShiftNumericUpDown.Value = value;
			}
		}

		public bool FrequencyShiftEnabled
		{
			get
			{
				return this.frequencyShiftCheckBox.Checked;
			}
			set
			{
				this.frequencyShiftCheckBox.Checked = value;
			}
		}

		public int FilterBandwidth
		{
			get
			{
				return (int)this.filterBandwidthNumericUpDown.Value;
			}
			set
			{
				value = this.ConstrainBandwidthForActiveBand(value);
				this.filterBandwidthNumericUpDown.SetBandwidth(MainForm.ClampControlValue(this.filterBandwidthNumericUpDown, value));
			}
		}

		public int FilterOrder
		{
			get
			{
				return (int)this.filterOrderNumericUpDown.Value;
			}
			set
			{
				this.filterOrderNumericUpDown.Value = MainForm.ClampControlValue(this.filterOrderNumericUpDown, value);
			}
		}

		public bool SquelchEnabled
		{
			get
			{
				return this.useSquelchCheckBox.Checked;
			}
			set
			{
				this.useSquelchCheckBox.Checked = value && this._vfo != null && MainForm.SupportsSquelch(this._vfo.DetectorType);
			}
		}

		public int SquelchThreshold
		{
			get
			{
				return (int)this.squelchNumericUpDown.Value;
			}
			set
			{
				this.squelchNumericUpDown.Value = MainForm.ClampControlValue(this.squelchNumericUpDown, value);
			}
		}

		public int CWShift
		{
			get
			{
				return (int)this.cwShiftNumericUpDown.Value;
			}
			set
			{
				this.cwShiftNumericUpDown.Value = MainForm.ClampControlValue(this.cwShiftNumericUpDown, value);
			}
		}

		public bool SnapToGrid
		{
			get
			{
				return this.snapFrequencyCheckBox.Checked;
			}
			set
			{
				this.snapFrequencyCheckBox.Checked = value;
			}
		}

		public bool SwapIq
		{
			get
			{
				return this.swapIQCheckBox.Checked;
			}
			set
			{
				this.swapIQCheckBox.Checked = value;
			}
		}

		public bool FmStereo
		{
			get
			{
				return this.fmStereoCheckBox.Checked;
			}
			set
			{
				this.fmStereoCheckBox.Checked = value;
			}
		}

		public bool MarkPeaks
		{
			get
			{
				return this.markPeaksCheckBox.Checked;
			}
			set
			{
				this.markPeaksCheckBox.Checked = value;
			}
		}

		public int AudioGain
		{
			get
			{
				return this.audioGainTrackBar.Value;
			}
			set
			{
				this.audioGainTrackBar.Value = value;
			}
		}

		public bool AudioIsMuted
		{
			get
			{
				return this._vfo.Muted;
			}
			set
			{
				this._vfo.Muted = value;
				this.UpdateMuteButton();
			}
		}

		public string SourceName
		{
			get
			{
				if (this.SourceIsWaveFile)
				{
					if (File.Exists(this._waveFile))
					{
						Uri uri = new Uri(this._waveFile);
						return uri.AbsolutePath;
					}
				}
				else
				{
					if (this.SourceIsSoundCard)
					{
						return "Sound Card";
					}
					if (this.SourceIsFrontEnd)
					{
						if (this._frontendController == null)
						{
							return string.Empty;
						}
						return this._frontendController.GetType().AssemblyQualifiedName;
					}
				}
				return string.Empty;
			}
		}

		public Type SourceType
		{
			get
			{
				if (this.SourceIsFrontEnd)
				{
					if (this._frontendController == null)
					{
						return null;
					}
					return this._frontendController.GetType();
				}
				return null;
			}
		}

		public object Source
		{
			get
			{
				if (this.SourceIsFrontEnd)
				{
					if (this._frontendController == null)
					{
						return null;
					}
					return this._frontendController;
				}
				return null;
			}
		}

		public bool FilterAudio
		{
			get
			{
				return this.filterAudioCheckBox.Checked;
			}
			set
			{
				this.filterAudioCheckBox.Checked = value;
			}
		}

		public bool UnityGain
		{
			get
			{
				return this.unityGainCheckBox.Checked;
			}
			set
			{
				this.unityGainCheckBox.Checked = value;
			}
		}

		public bool UseAgc
		{
			get
			{
				return this.agcCheckBox.Checked;
			}
			set
			{
				this.agcCheckBox.Checked = value;
			}
		}

		public bool AgcHang
		{
			get
			{
				return this.agcUseHangCheckBox.Checked;
			}
			set
			{
				this.agcUseHangCheckBox.Checked = value;
			}
		}

		public int AgcThreshold
		{
			get
			{
				return (int)this.agcThresholdNumericUpDown.Value;
			}
			set
			{
				// 量程收到负 80 之后，远程控制和旧配置都可能送来更低的刻度；
				// NumericUpDown 超界直接抛 ArgumentOutOfRangeException，这里一律夹到边界。
				this.agcThresholdNumericUpDown.Value = MainForm.ClampControlValue(this.agcThresholdNumericUpDown, value);
			}
		}

		public int AgcDecay
		{
			get
			{
				return (int)this.agcDecayNumericUpDown.Value;
			}
			set
			{
				this.agcDecayNumericUpDown.Value = value;
			}
		}

		public int AgcSlope
		{
			get
			{
				return (int)this.agcSlopeNumericUpDown.Value;
			}
			set
			{
				this.agcSlopeNumericUpDown.Value = value;
			}
		}

		public float SAttack
		{
			get
			{
				return (float)this.sAttackTrackBar.Value / (float)this.sAttackTrackBar.Maximum;
			}
			set
			{
				this.sAttackTrackBar.Value = (int)(value * (float)this.sAttackTrackBar.Maximum);
			}
		}

		public float SDecay
		{
			get
			{
				return (float)this.sDecayTrackBar.Value / (float)this.sDecayTrackBar.Maximum;
			}
			set
			{
				this.sDecayTrackBar.Value = (int)(value * (float)this.sDecayTrackBar.Maximum);
			}
		}

		public float WAttack
		{
			get
			{
				return (float)this.wAttackTrackBar.Value / (float)this.wAttackTrackBar.Maximum;
			}
			set
			{
				this.wAttackTrackBar.Value = (int)(value * (float)this.wAttackTrackBar.Maximum);
			}
		}

		public float WDecay
		{
			get
			{
				return (float)this.wDecayTrackBar.Value / (float)this.wDecayTrackBar.Maximum;
			}
			set
			{
				this.wDecayTrackBar.Value = (int)(value * (float)this.wDecayTrackBar.Maximum);
			}
		}

		public int Zoom
		{
			get
			{
				return this.fftZoomTrackBar.Value;
			}
			set
			{
				this.fftZoomTrackBar.Value = value;
			}
		}

		public bool UseTimeMarkers
		{
			get
			{
				return this.useTimestampsCheckBox.Checked;
			}
			set
			{
				this.useTimestampsCheckBox.Checked = value;
			}
		}

		public string RdsProgramService
		{
			get
			{
				return this._vfo.RdsStationName;
			}
		}

		public string RdsRadioText
		{
			get
			{
				return this._vfo.RdsStationText;
			}
		}

		public ushort RdsPICode
		{
			get
			{
				return this._vfo.RdsPICode;
			}
		}

		public bool RdsUseFEC
		{
			get
			{
				return this._vfo.RdsUseFEC;
			}
			set
			{
				this._vfo.RdsUseFEC = value;
			}
		}

		public int RFBandwidth
		{
			get
			{
				return (int)this._vfo.SampleRate;
			}
		}

		public int RFDisplayBandwidth
		{
			get
			{
				return this._usableSpectrumWidth;
			}
		}

		public bool SourceIsWaveFile
		{
			get
			{
				return this.iqSourceComboBox.SelectedIndex == this.iqSourceComboBox.Items.Count - 2;
			}
		}

		public bool SourceIsSoundCard
		{
			get
			{
				return this.iqSourceComboBox.SelectedIndex == this.iqSourceComboBox.Items.Count - 1;
			}
		}

		public bool SourceIsFrontEnd
		{
			get
			{
				if (!this.SourceIsSoundCard)
				{
					return !this.SourceIsWaveFile;
				}
				return false;
			}
		}

		public bool SourceIsTunable
		{
			get
			{
				if (!this.SourceIsSoundCard && !this.SourceIsWaveFile)
				{
					if (this._frontendController == null)
					{
						return false;
					}
					if (this._frontendController is ITunableSource)
					{
						return ((ITunableSource)this._frontendController).CanTune;
					}
					return false;
				}
				return false;
			}
		}

		public bool IsSquelchOpen
		{
			get
			{
				return this._vfo.IsSquelchOpen;
			}
		}

		public int FFTResolution
		{
			get
			{
				return this._fftBins;
			}
		}

		public float FFTRange
		{
			get
			{
				return (float)this.spectrumAnalyzer.DisplayRange;
			}
		}

		public float FFTOffset
		{
			get
			{
				return (float)this.spectrumAnalyzer.DisplayOffset;
			}
		}

		public int FFTContrast
		{
			get
			{
				return this.spectrumAnalyzer.Contrast;
			}
		}

		public ColorBlend Gradient
		{
			get
			{
				return this.spectrumAnalyzer.VerticalLinesGradient;
			}
		}

		public SpectrumStyle FFTSpectrumStyle
		{
			get
			{
				return this.spectrumAnalyzer.SpectrumStyle;
			}
		}

		public int StepSize
		{
			get
			{
				return this._stepSize;
			}
			set
			{
				if (this.SetStepSize(value))
				{
					this._stepSize = value;
				}
			}
		}

		public bool BypassDemodulation
		{
			get
			{
				return this._vfo.BypassDemodulation;
			}
			set
			{
				this._vfo.BypassDemodulation = value;
			}
		}

		public int TunableBandwidth
		{
			get
			{
				return (int)Math.Ceiling((double)((float)this._usableSpectrumWidth * this._tuningLimit * 2f));
			}
		}

		public TuningStyle TuningStyle
		{
			get
			{
				return this._tuningStyle;
			}
			set
			{
				if (!this._tuningStyleFreezed)
				{
					this._tuningStyle = value;
				}
				this.UpdateTuningStyle();
			}
		}

		public int IFOffset
		{
			get
			{
				return this._ifOffset;
			}
		}

		public float TuningLimit
		{
			get
			{
				return this._tuningLimit;
			}
			set
			{
				if (value != this._tuningLimit)
				{
					this._tuningLimit = value;
					this._tuningLimit = Math.Min(0.5f, this._tuningLimit);
					this._tuningLimit = Math.Max(0.1f, this._tuningLimit);
					this.UpdateTunableBandwidth();
				}
			}
		}

		public float VisualSNR
		{
			get
			{
				return this.spectrumAnalyzer.VisualSNR;
			}
		}

		public bool TuningStyleFreezed
		{
			get
			{
				return this._tuningStyleFreezed;
			}
			set
			{
				this._tuningStyleFreezed = value;
				this.tuningStyleButton.Enabled = !this._tuningStyleFreezed;
			}
		}

		public bool UseFFTSource
		{
			get
			{
				if (this._frontendController is IFFTSource)
				{
					return (this._frontendController as IFFTSource).FFTEnabled;
				}
				return false;
			}
		}

		public double AudioSampleRate
		{
			get
			{
				return this._streamControl.AudioSampleRate;
			}
		}

		public event PropertyChangedEventHandler PropertyChanged;

		public event CustomPaintEventHandler WaterfallCustomPaint;

		public event CustomPaintEventHandler SpectrumAnalyzerCustomPaint;

		public event CustomPaintEventHandler SpectrumAnalyzerBackgroundCustomPaint;

		private void InitializeComponent()
		{
			this.components = new Container();
			ComponentResourceManager componentResourceManager = new ComponentResourceManager(typeof(MainForm));
			this.openDlg = new OpenFileDialog();
			this.iqTimer = new System.Windows.Forms.Timer(this.components);
			this.fftContrastTrackBar = new A11yTrackBar();
			this.fftZoomTrackBar = new A11yTrackBar();
			this.label19 = new Label();
			this.label20 = new Label();
			this.controlPanel = new Panel();
			this.sourceCollapsiblePanel = new SDRSharp.CollapsiblePanel.CollapsiblePanel();
			this.sourceTableLayoutPanel = new TableLayoutPanel();
			this.iqSourceComboBox = new ComboBox();
			this.radioCollapsiblePanel = new SDRSharp.CollapsiblePanel.CollapsiblePanel();
			this.radioTableLayoutPanel = new TableLayoutPanel();
			this.swapIQCheckBox = new CheckBox();
			this.frequencyShiftCheckBox = new CheckBox();
			this.tableLayoutPanel7 = new TableLayoutPanel();
			this.amRadioButton = new RadioButton();
			this.nfmRadioButton = new RadioButton();
			this.lsbRadioButton = new RadioButton();
			this.usbRadioButton = new RadioButton();
			this.wfmRadioButton = new RadioButton();
			this.dsbRadioButton = new RadioButton();
			this.cwRadioButton = new RadioButton();
			this.rawRadioButton = new RadioButton();
			this.useSquelchCheckBox = new CheckBox();
			this.stepSizeComboBox = new ComboBox();
			this.cwShiftNumericUpDown = new NumericUpDown();
			this.label18 = new Label();
			this.label15 = new Label();
			this.squelchNumericUpDown = new NumericUpDown();
			this.filterBandwidthNumericUpDown = new MainForm.BandwidthNumericUpDown();
			this.label1 = new Label();
			this.label5 = new Label();
			this.filterOrderNumericUpDown = new NumericUpDown();
			this.frequencyShiftNumericUpDown = new NumericUpDown();
			this.filterTypeComboBox = new ComboBox();
			this.label16 = new Label();
			this.correctIQCheckBox = new CheckBox();
			this.snapFrequencyCheckBox = new CheckBox();
			this.lockCarrierCheckBox = new CheckBox();
			this.fmStereoCheckBox = new CheckBox();
			this.useAntiFadingCheckBox = new CheckBox();
			this.audioCollapsiblePanel = new SDRSharp.CollapsiblePanel.CollapsiblePanel();
			this.tableLayoutPanel1 = new TableLayoutPanel();
			this.label13 = new Label();
			this.sampleRateComboBox = new ComboBox();
			this.label11 = new Label();
			this.inputDeviceComboBox = new ComboBox();
			this.label12 = new Label();
			this.outputDeviceComboBox = new ComboBox();
			this.latencyNumericUpDown = new NumericUpDown();
			this.label6 = new Label();
			this.unityGainCheckBox = new CheckBox();
			this.filterAudioCheckBox = new CheckBox();
			this.agcCollapsiblePanel = new SDRSharp.CollapsiblePanel.CollapsiblePanel();
			this.tableLayoutPanel2 = new TableLayoutPanel();
			this.agcCheckBox = new CheckBox();
			this.agcSlopeNumericUpDown = new NumericUpDown();
			this.agcUseHangCheckBox = new CheckBox();
			this.label22 = new Label();
			this.label4 = new Label();
			this.agcDecayNumericUpDown = new NumericUpDown();
			this.label10 = new Label();
			this.agcThresholdNumericUpDown = new NumericUpDown();
			this.fftCollapsiblePanel = new SDRSharp.CollapsiblePanel.CollapsiblePanel();
			this.tableLayoutPanel3 = new TableLayoutPanel();
			this.label7 = new Label();
			this.viewComboBox = new ComboBox();
			this.label8 = new Label();
			this.fftWindowComboBox = new ComboBox();
			this.label21 = new Label();
			this.fftResolutionComboBox = new ComboBox();
			this.groupBox1 = new GroupBox();
			this.tableLayoutPanel5 = new TableLayoutPanel();
			this.label28 = new Label();
			this.fftSpeedTrackBar = new A11yTrackBar();
			this.smoothingGroupBox = new GroupBox();
			this.tableLayoutPanel4 = new TableLayoutPanel();
			this.label23 = new Label();
			this.wDecayTrackBar = new A11yTrackBar();
			this.wAttackTrackBar = new A11yTrackBar();
			this.label25 = new Label();
			this.sDecayTrackBar = new A11yTrackBar();
			this.sAttackTrackBar = new A11yTrackBar();
			this.label24 = new Label();
			this.label26 = new Label();
			this.markPeaksCheckBox = new CheckBox();
			this.useTimestampsCheckBox = new CheckBox();
			this.label14 = new Label();
			this.gradientButton = new Button();
			this.label3 = new Label();
			this.spectrumStyleComboBox = new ComboBox();
			this.fftOffsetTrackBar = new A11yTrackBar();
			this.fftRangeTrackBar = new A11yTrackBar();
			this.audioGainTrackBar = new A11yTrackBar();
			this.label17 = new Label();
			this.scrollPanel = new Panel();
			this.rightTableLayoutPanel = new TableLayoutPanel();
			this.label2 = new Label();
			this.centerPanel = new Panel();
			this.spectrumPanel = new Panel();
			this.spectrumSplitter = new Splitter();
			this.waterfall = new Waterfall();
			this.spectrumAnalyzer = new SpectrumAnalyzer();
			this.bottomSplitter = new Splitter();
			this.bottomPluginPanel = new TableLayoutPanel();
			this.topSplitter = new Splitter();
			this.topPluginPanel = new TableLayoutPanel();
			this.rightSplitter = new Splitter();
			this.leftSplitter = new Splitter();
			this.leftPluginPanel = new TableLayoutPanel();
			this.rightPluginPanel = new TableLayoutPanel();
			this.settingsTableLayoutPanel = new TableLayoutPanel();
			this.playStopButton = new Button();
			this.configureSourceButton = new Button();
			this.toggleMenuButton = new Button();
			this.muteButton = new Button();
			this.vfoFrequencyEdit = new SDRSharp.FrequencyEdit.FrequencyEdit();
			this.tuningStyleButton = new Button();
			this.logoPictureBox = new PictureBox();
			this.menuSpacerPanel = new Panel();
			((ISupportInitialize)this.fftContrastTrackBar).BeginInit();
			((ISupportInitialize)this.fftZoomTrackBar).BeginInit();
			this.controlPanel.SuspendLayout();
			this.sourceCollapsiblePanel.Content.SuspendLayout();
			this.sourceCollapsiblePanel.SuspendLayout();
			this.sourceTableLayoutPanel.SuspendLayout();
			this.radioCollapsiblePanel.Content.SuspendLayout();
			this.radioCollapsiblePanel.SuspendLayout();
			this.radioTableLayoutPanel.SuspendLayout();
			this.tableLayoutPanel7.SuspendLayout();
			((ISupportInitialize)this.cwShiftNumericUpDown).BeginInit();
			((ISupportInitialize)this.squelchNumericUpDown).BeginInit();
			((ISupportInitialize)this.filterBandwidthNumericUpDown).BeginInit();
			((ISupportInitialize)this.filterOrderNumericUpDown).BeginInit();
			((ISupportInitialize)this.frequencyShiftNumericUpDown).BeginInit();
			this.audioCollapsiblePanel.Content.SuspendLayout();
			this.audioCollapsiblePanel.SuspendLayout();
			this.tableLayoutPanel1.SuspendLayout();
			((ISupportInitialize)this.latencyNumericUpDown).BeginInit();
			this.agcCollapsiblePanel.Content.SuspendLayout();
			this.agcCollapsiblePanel.SuspendLayout();
			this.tableLayoutPanel2.SuspendLayout();
			((ISupportInitialize)this.agcSlopeNumericUpDown).BeginInit();
			((ISupportInitialize)this.agcDecayNumericUpDown).BeginInit();
			((ISupportInitialize)this.agcThresholdNumericUpDown).BeginInit();
			this.fftCollapsiblePanel.Content.SuspendLayout();
			this.fftCollapsiblePanel.SuspendLayout();
			this.tableLayoutPanel3.SuspendLayout();
			this.groupBox1.SuspendLayout();
			this.tableLayoutPanel5.SuspendLayout();
			((ISupportInitialize)this.fftSpeedTrackBar).BeginInit();
			this.smoothingGroupBox.SuspendLayout();
			this.tableLayoutPanel4.SuspendLayout();
			((ISupportInitialize)this.wDecayTrackBar).BeginInit();
			((ISupportInitialize)this.wAttackTrackBar).BeginInit();
			((ISupportInitialize)this.sDecayTrackBar).BeginInit();
			((ISupportInitialize)this.sAttackTrackBar).BeginInit();
			((ISupportInitialize)this.fftOffsetTrackBar).BeginInit();
			((ISupportInitialize)this.fftRangeTrackBar).BeginInit();
			((ISupportInitialize)this.audioGainTrackBar).BeginInit();
			this.scrollPanel.SuspendLayout();
			this.rightTableLayoutPanel.SuspendLayout();
			this.centerPanel.SuspendLayout();
			this.spectrumPanel.SuspendLayout();
			this.settingsTableLayoutPanel.SuspendLayout();
			((ISupportInitialize)this.logoPictureBox).BeginInit();
			base.SuspendLayout();
			this.openDlg.DefaultExt = "wav";
			this.openDlg.Filter = "WAV files|*.wav";
			this.iqTimer.Enabled = true;
			this.iqTimer.Tick += this.iqTimer_Tick;
			this.fftContrastTrackBar.Anchor = (AnchorStyles.Top | AnchorStyles.Bottom);
			this.fftContrastTrackBar.Location = new Point(3, 186);
			this.fftContrastTrackBar.Maximum = 24;
			this.fftContrastTrackBar.Minimum = -24;
			this.fftContrastTrackBar.Name = "fftContrastTrackBar";
			this.fftContrastTrackBar.Orientation = Orientation.Vertical;
			this.fftContrastTrackBar.RightToLeftLayout = true;
			this.fftContrastTrackBar.Size = new Size(45, 151);
			this.fftContrastTrackBar.TabIndex = 1;
			this.fftContrastTrackBar.TickFrequency = 6;
			this.fftContrastTrackBar.TickStyle = TickStyle.Both;
			this.fftContrastTrackBar.ValueChanged += this.fftContrastTrackBar_Changed;
			this.fftZoomTrackBar.Anchor = (AnchorStyles.Top | AnchorStyles.Bottom);
			this.fftZoomTrackBar.Location = new Point(3, 16);
			this.fftZoomTrackBar.Maximum = 50;
			this.fftZoomTrackBar.Name = "fftZoomTrackBar";
			this.fftZoomTrackBar.Orientation = Orientation.Vertical;
			this.fftZoomTrackBar.RightToLeftLayout = true;
			this.fftZoomTrackBar.Size = new Size(45, 151);
			this.fftZoomTrackBar.TabIndex = 0;
			this.fftZoomTrackBar.TickFrequency = 5;
			this.fftZoomTrackBar.TickStyle = TickStyle.Both;
			this.fftZoomTrackBar.ValueChanged += this.fftZoomTrackBar_ValueChanged;
			this.label19.Anchor = AnchorStyles.None;
			this.label19.AutoSize = true;
			this.label19.Location = new Point(9, 0);
			this.label19.Name = "label19";
			this.label19.Size = new Size(34, 13);
			this.label19.TabIndex = 19;
			this.label19.Text = "缩放";
			this.label19.TextAlign = ContentAlignment.MiddleCenter;
			this.label20.Anchor = AnchorStyles.None;
			this.label20.AutoSize = true;
			this.label20.Location = new Point(3, 170);
			this.label20.Name = "label20";
			this.label20.Size = new Size(46, 13);
			this.label20.TabIndex = 20;
			this.label20.Text = "对比度";
			this.label20.TextAlign = ContentAlignment.MiddleCenter;
			this.controlPanel.AutoSize = true;
			this.controlPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			this.controlPanel.Controls.Add(this.sourceCollapsiblePanel);
			this.controlPanel.Controls.Add(this.radioCollapsiblePanel);
			this.controlPanel.Controls.Add(this.audioCollapsiblePanel);
			this.controlPanel.Controls.Add(this.fftCollapsiblePanel);
			this.controlPanel.Controls.Add(this.agcCollapsiblePanel);
			this.controlPanel.Location = new Point(0, 0);
			this.controlPanel.Margin = new Padding(0);
			this.controlPanel.Name = "controlPanel";
			this.controlPanel.Size = new Size(227, 1218);
			this.controlPanel.TabIndex = 25;
			this.sourceCollapsiblePanel.AutoHeight = true;
			this.sourceCollapsiblePanel.Content.Controls.Add(this.sourceTableLayoutPanel);
			this.sourceCollapsiblePanel.Content.Location = new Point(0, 24);
			this.sourceCollapsiblePanel.Content.Margin = new Padding(2);
			this.sourceCollapsiblePanel.Content.Name = "Content";
			this.sourceCollapsiblePanel.Content.Size = new Size(224, 28);
			this.sourceCollapsiblePanel.Content.TabIndex = 1;
			this.sourceCollapsiblePanel.Location = new Point(0, 0);
			this.sourceCollapsiblePanel.Margin = new Padding(0);
			this.sourceCollapsiblePanel.Name = "sourceCollapsiblePanel";
			this.sourceCollapsiblePanel.NextPanel = this.radioCollapsiblePanel;
			this.sourceCollapsiblePanel.PanelTitle = "信号源";
			this.sourceCollapsiblePanel.Size = new Size(224, 52);
			this.sourceCollapsiblePanel.TabIndex = 0;
			this.sourceTableLayoutPanel.Anchor = (AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right);
			this.sourceTableLayoutPanel.AutoSize = true;
			this.sourceTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			this.sourceTableLayoutPanel.ColumnCount = 1;
			this.sourceTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			this.sourceTableLayoutPanel.Controls.Add(this.iqSourceComboBox, 0, 0);
			this.sourceTableLayoutPanel.Location = new Point(0, 0);
			this.sourceTableLayoutPanel.Margin = new Padding(0);
			this.sourceTableLayoutPanel.Name = "sourceTableLayoutPanel";
			this.sourceTableLayoutPanel.RowCount = 2;
			this.sourceTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.sourceTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			this.sourceTableLayoutPanel.Size = new Size(224, 27);
			this.sourceTableLayoutPanel.TabIndex = 0;
			this.iqSourceComboBox.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.iqSourceComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
			this.iqSourceComboBox.DropDownWidth = 250;
			this.iqSourceComboBox.FormattingEnabled = true;
			this.iqSourceComboBox.Location = new Point(3, 3);
			this.iqSourceComboBox.Name = "iqSourceComboBox";
			this.iqSourceComboBox.Size = new Size(218, 21);
			this.iqSourceComboBox.TabIndex = 0;
			this.iqSourceComboBox.SelectedIndexChanged += this.iqSourceComboBox_SelectedIndexChanged;
			this.radioCollapsiblePanel.AutoHeight = false;
			this.radioCollapsiblePanel.Content.Controls.Add(this.radioTableLayoutPanel);
			this.radioCollapsiblePanel.Content.Location = new Point(0, 24);
			this.radioCollapsiblePanel.Content.Name = "Content";
			this.radioCollapsiblePanel.Content.Size = new Size(224, 341);
			this.radioCollapsiblePanel.Content.TabIndex = 1;
			this.radioCollapsiblePanel.Location = new Point(0, 52);
			this.radioCollapsiblePanel.Margin = new Padding(0);
			this.radioCollapsiblePanel.Name = "radioCollapsiblePanel";
			this.radioCollapsiblePanel.NextPanel = this.audioCollapsiblePanel;
			this.radioCollapsiblePanel.PanelTitle = "接收机";
			this.radioCollapsiblePanel.Size = new Size(224, 365);
			this.radioCollapsiblePanel.TabIndex = 1;
			this.radioTableLayoutPanel.Anchor = (AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right);
			this.radioTableLayoutPanel.ColumnCount = 4;
			this.radioTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
			this.radioTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
			this.radioTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
			this.radioTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
			this.radioTableLayoutPanel.Controls.Add(this.swapIQCheckBox, 2, 10);
			this.radioTableLayoutPanel.Controls.Add(this.frequencyShiftCheckBox, 0, 1);
			this.radioTableLayoutPanel.Controls.Add(this.tableLayoutPanel7, 0, 0);
			this.radioTableLayoutPanel.Controls.Add(this.useSquelchCheckBox, 0, 5);
			this.radioTableLayoutPanel.Controls.Add(this.stepSizeComboBox, 2, 8);
			this.radioTableLayoutPanel.Controls.Add(this.cwShiftNumericUpDown, 2, 6);
			this.radioTableLayoutPanel.Controls.Add(this.label18, 2, 7);
			this.radioTableLayoutPanel.Controls.Add(this.label15, 2, 5);
			this.radioTableLayoutPanel.Controls.Add(this.squelchNumericUpDown, 0, 6);
			this.radioTableLayoutPanel.Controls.Add(this.filterBandwidthNumericUpDown, 0, 4);
			this.radioTableLayoutPanel.Controls.Add(this.label1, 0, 3);
			this.radioTableLayoutPanel.Controls.Add(this.label5, 2, 3);
			this.radioTableLayoutPanel.Controls.Add(this.filterOrderNumericUpDown, 2, 4);
			this.radioTableLayoutPanel.Controls.Add(this.frequencyShiftNumericUpDown, 1, 1);
			this.radioTableLayoutPanel.Controls.Add(this.filterTypeComboBox, 1, 2);
			this.radioTableLayoutPanel.Controls.Add(this.label16, 0, 2);
			this.radioTableLayoutPanel.Controls.Add(this.correctIQCheckBox, 2, 9);
			this.radioTableLayoutPanel.Controls.Add(this.snapFrequencyCheckBox, 0, 8);
			this.radioTableLayoutPanel.Controls.Add(this.lockCarrierCheckBox, 0, 9);
			this.radioTableLayoutPanel.Controls.Add(this.fmStereoCheckBox, 0, 7);
			this.radioTableLayoutPanel.Controls.Add(this.useAntiFadingCheckBox, 0, 10);
			this.radioTableLayoutPanel.Location = new Point(0, 0);
			this.radioTableLayoutPanel.Name = "radioTableLayoutPanel";
			this.radioTableLayoutPanel.RowCount = 11;
			this.radioTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			this.radioTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.radioTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.radioTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.radioTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.radioTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.radioTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.radioTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.radioTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.radioTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.radioTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.radioTableLayoutPanel.Size = new Size(224, 341);
			this.radioTableLayoutPanel.TabIndex = 34;
			this.swapIQCheckBox.Anchor = AnchorStyles.Right;
			this.swapIQCheckBox.AutoSize = true;
			this.radioTableLayoutPanel.SetColumnSpan(this.swapIQCheckBox, 2);
			this.swapIQCheckBox.Location = new Point(143, 321);
			this.swapIQCheckBox.Name = "swapIQCheckBox";
			this.swapIQCheckBox.RightToLeft = RightToLeft.Yes;
			this.swapIQCheckBox.Size = new Size(79, 17);
			this.swapIQCheckBox.TabIndex = 10;
			this.swapIQCheckBox.Text = "交换 I && Q";
			this.swapIQCheckBox.UseVisualStyleBackColor = true;
			this.swapIQCheckBox.CheckedChanged += this.swapIQCheckBox_CheckedChanged;
			this.frequencyShiftCheckBox.Anchor = AnchorStyles.Left;
			this.frequencyShiftCheckBox.AutoSize = true;
			this.frequencyShiftCheckBox.Location = new Point(3, 106);
			this.frequencyShiftCheckBox.Name = "frequencyShiftCheckBox";
			this.frequencyShiftCheckBox.Size = new Size(47, 17);
			this.frequencyShiftCheckBox.TabIndex = 7;
			this.frequencyShiftCheckBox.Text = "频移";
			this.frequencyShiftCheckBox.UseVisualStyleBackColor = true;
			this.frequencyShiftCheckBox.CheckedChanged += this.frequencyShiftCheckBox_CheckStateChanged;
			this.tableLayoutPanel7.Anchor = (AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right);
			this.tableLayoutPanel7.ColumnCount = 4;
			this.radioTableLayoutPanel.SetColumnSpan(this.tableLayoutPanel7, 4);
			this.tableLayoutPanel7.ColumnStyles.Add(new ColumnStyle());
			this.tableLayoutPanel7.ColumnStyles.Add(new ColumnStyle());
			this.tableLayoutPanel7.ColumnStyles.Add(new ColumnStyle());
			this.tableLayoutPanel7.ColumnStyles.Add(new ColumnStyle());
			this.tableLayoutPanel7.Controls.Add(this.amRadioButton, 1, 0);
			this.tableLayoutPanel7.Controls.Add(this.nfmRadioButton, 0, 0);
			this.tableLayoutPanel7.Controls.Add(this.lsbRadioButton, 2, 0);
			this.tableLayoutPanel7.Controls.Add(this.usbRadioButton, 3, 0);
			this.tableLayoutPanel7.Controls.Add(this.wfmRadioButton, 0, 1);
			this.tableLayoutPanel7.Controls.Add(this.dsbRadioButton, 1, 1);
			this.tableLayoutPanel7.Controls.Add(this.cwRadioButton, 2, 1);
			this.tableLayoutPanel7.Controls.Add(this.rawRadioButton, 3, 1);
			this.tableLayoutPanel7.Location = new Point(3, 3);
			this.tableLayoutPanel7.Name = "tableLayoutPanel7";
			this.tableLayoutPanel7.RowCount = 2;
			this.tableLayoutPanel7.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
			this.tableLayoutPanel7.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
			this.tableLayoutPanel7.Size = new Size(219, 94);
			this.tableLayoutPanel7.TabIndex = 0;
			this.amRadioButton.Anchor = AnchorStyles.Left;
			this.amRadioButton.AutoSize = true;
			this.amRadioButton.Location = new Point(60, 15);
			this.amRadioButton.Name = "amRadioButton";
			this.amRadioButton.Size = new Size(41, 17);
			this.amRadioButton.TabIndex = 1;
			this.amRadioButton.Text = "AM";
			this.amRadioButton.UseVisualStyleBackColor = true;
			this.amRadioButton.CheckedChanged += this.modeRadioButton_CheckStateChanged;
			this.nfmRadioButton.Anchor = AnchorStyles.Left;
			this.nfmRadioButton.AutoSize = true;
			this.nfmRadioButton.Location = new Point(3, 15);
			this.nfmRadioButton.Name = "nfmRadioButton";
			this.nfmRadioButton.Size = new Size(48, 17);
			this.nfmRadioButton.TabIndex = 0;
			this.nfmRadioButton.Text = "NFM";
			this.nfmRadioButton.UseVisualStyleBackColor = true;
			this.nfmRadioButton.CheckedChanged += this.modeRadioButton_CheckStateChanged;
			this.lsbRadioButton.Anchor = AnchorStyles.Left;
			this.lsbRadioButton.AutoSize = true;
			this.lsbRadioButton.Location = new Point(113, 15);
			this.lsbRadioButton.Name = "lsbRadioButton";
			this.lsbRadioButton.Size = new Size(45, 17);
			this.lsbRadioButton.TabIndex = 2;
			this.lsbRadioButton.Text = "LSB";
			this.lsbRadioButton.UseVisualStyleBackColor = true;
			this.lsbRadioButton.CheckedChanged += this.modeRadioButton_CheckStateChanged;
			this.usbRadioButton.Anchor = AnchorStyles.Left;
			this.usbRadioButton.AutoSize = true;
			this.usbRadioButton.Location = new Point(164, 15);
			this.usbRadioButton.Name = "usbRadioButton";
			this.usbRadioButton.Size = new Size(47, 17);
			this.usbRadioButton.TabIndex = 3;
			this.usbRadioButton.Text = "USB";
			this.usbRadioButton.UseVisualStyleBackColor = true;
			this.usbRadioButton.CheckedChanged += this.modeRadioButton_CheckStateChanged;
			this.wfmRadioButton.Anchor = AnchorStyles.Left;
			this.wfmRadioButton.AutoSize = true;
			this.wfmRadioButton.Location = new Point(3, 62);
			this.wfmRadioButton.Name = "wfmRadioButton";
			this.wfmRadioButton.Size = new Size(51, 17);
			this.wfmRadioButton.TabIndex = 4;
			this.wfmRadioButton.Text = "WFM";
			this.wfmRadioButton.UseVisualStyleBackColor = true;
			this.wfmRadioButton.CheckedChanged += this.modeRadioButton_CheckStateChanged;
			this.dsbRadioButton.Anchor = AnchorStyles.Left;
			this.dsbRadioButton.AutoSize = true;
			this.dsbRadioButton.Location = new Point(60, 62);
			this.dsbRadioButton.Name = "dsbRadioButton";
			this.dsbRadioButton.Size = new Size(47, 17);
			this.dsbRadioButton.TabIndex = 5;
			this.dsbRadioButton.Text = "DSB";
			this.dsbRadioButton.UseVisualStyleBackColor = true;
			this.dsbRadioButton.CheckedChanged += this.modeRadioButton_CheckStateChanged;
			this.cwRadioButton.Anchor = AnchorStyles.Left;
			this.cwRadioButton.AutoSize = true;
			this.cwRadioButton.Location = new Point(113, 62);
			this.cwRadioButton.Name = "cwRadioButton";
			this.cwRadioButton.Size = new Size(43, 17);
			this.cwRadioButton.TabIndex = 6;
			this.cwRadioButton.Text = "CW";
			this.cwRadioButton.UseVisualStyleBackColor = true;
			this.cwRadioButton.CheckedChanged += this.modeRadioButton_CheckStateChanged;
			this.rawRadioButton.Anchor = AnchorStyles.Left;
			this.rawRadioButton.AutoSize = true;
			this.rawRadioButton.Location = new Point(164, 62);
			this.rawRadioButton.Name = "rawRadioButton";
			this.rawRadioButton.Size = new Size(51, 17);
			this.rawRadioButton.TabIndex = 7;
			this.rawRadioButton.Text = "RAW";
			this.rawRadioButton.UseVisualStyleBackColor = true;
			this.rawRadioButton.CheckedChanged += this.modeRadioButton_CheckStateChanged;
			this.useSquelchCheckBox.Anchor = AnchorStyles.Left;
			this.useSquelchCheckBox.AutoSize = true;
			this.radioTableLayoutPanel.SetColumnSpan(this.useSquelchCheckBox, 2);
			this.useSquelchCheckBox.Location = new Point(3, 199);
			this.useSquelchCheckBox.Name = "useSquelchCheckBox";
			this.useSquelchCheckBox.Size = new Size(65, 17);
			this.useSquelchCheckBox.TabIndex = 4;
			this.useSquelchCheckBox.Text = "静噪";
			this.useSquelchCheckBox.UseVisualStyleBackColor = true;
			this.useSquelchCheckBox.CheckedChanged += this.useSquelchCheckBox_CheckedChanged;
			this.stepSizeComboBox.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.radioTableLayoutPanel.SetColumnSpan(this.stepSizeComboBox, 2);
			this.stepSizeComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
			this.stepSizeComboBox.FormattingEnabled = true;
			this.stepSizeComboBox.Location = new Point(114, 271);
			this.stepSizeComboBox.Name = "stepSizeComboBox";
			this.stepSizeComboBox.Size = new Size(108, 21);
			this.stepSizeComboBox.TabIndex = 6;
			this.stepSizeComboBox.SelectedIndexChanged += this.stepSizeComboBox_SelectedIndexChanged;
			this.cwShiftNumericUpDown.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.radioTableLayoutPanel.SetColumnSpan(this.cwShiftNumericUpDown, 2);
			this.cwShiftNumericUpDown.Enabled = false;
			this.cwShiftNumericUpDown.Location = new Point(114, 222);
			this.cwShiftNumericUpDown.Maximum = new decimal(new int[4]
			{
				2000,
				0,
				0,
				0
			});
			this.cwShiftNumericUpDown.Minimum = new decimal(new int[4]
			{
				2000,
				0,
				0,
				-2147483648
			});
			this.cwShiftNumericUpDown.Name = "cwShiftNumericUpDown";
			this.cwShiftNumericUpDown.Size = new Size(108, 20);
			this.cwShiftNumericUpDown.TabIndex = 9;
			this.cwShiftNumericUpDown.TextAlign = HorizontalAlignment.Right;
			this.cwShiftNumericUpDown.ThousandsSeparator = true;
			this.cwShiftNumericUpDown.Value = new decimal(new int[4]
			{
				1000,
				0,
				0,
				0
			});
			this.cwShiftNumericUpDown.ValueChanged += this.cwShiftNumericUpDown_ValueChanged;
			this.label18.Anchor = AnchorStyles.Left;
			this.label18.AutoSize = true;
			this.radioTableLayoutPanel.SetColumnSpan(this.label18, 2);
			this.label18.Location = new Point(114, 250);
			this.label18.Name = "label18";
			this.label18.Size = new Size(52, 13);
			this.label18.TabIndex = 19;
			this.label18.Text = "步进";
			this.label18.TextAlign = ContentAlignment.MiddleLeft;
			this.label15.Anchor = AnchorStyles.Left;
			this.label15.AutoSize = true;
			this.radioTableLayoutPanel.SetColumnSpan(this.label15, 2);
			this.label15.Location = new Point(114, 201);
			this.label15.Name = "label15";
			this.label15.Size = new Size(49, 13);
			this.label15.TabIndex = 16;
			this.label15.Text = "CW 频移";
			this.label15.TextAlign = ContentAlignment.MiddleLeft;
			this.squelchNumericUpDown.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.radioTableLayoutPanel.SetColumnSpan(this.squelchNumericUpDown, 2);
			this.squelchNumericUpDown.Enabled = false;
			this.squelchNumericUpDown.Location = new Point(3, 222);
			this.squelchNumericUpDown.Name = "squelchNumericUpDown";
			this.squelchNumericUpDown.Size = new Size(105, 20);
			this.squelchNumericUpDown.TabIndex = 5;
			this.squelchNumericUpDown.TextAlign = HorizontalAlignment.Right;
			this.squelchNumericUpDown.ValueChanged += this.squelchNumericUpDown_ValueChanged;
			this.filterBandwidthNumericUpDown.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.radioTableLayoutPanel.SetColumnSpan(this.filterBandwidthNumericUpDown, 2);
			this.filterBandwidthNumericUpDown.Increment = new decimal(new int[4]
			{
				10,
				0,
				0,
				0
			});
			this.filterBandwidthNumericUpDown.Location = new Point(3, 173);
			this.filterBandwidthNumericUpDown.Maximum = new decimal(new int[4]
			{
				250000,
				0,
				0,
				0
			});
			this.filterBandwidthNumericUpDown.Minimum = new decimal(new int[4]
			{
				10,
				0,
				0,
				0
			});
			this.filterBandwidthNumericUpDown.Name = "filterBandwidthNumericUpDown";
			this.filterBandwidthNumericUpDown.Size = new Size(105, 20);
			this.filterBandwidthNumericUpDown.TabIndex = 1;
			this.filterBandwidthNumericUpDown.TextAlign = HorizontalAlignment.Right;
			this.filterBandwidthNumericUpDown.ThousandsSeparator = true;
			this.filterBandwidthNumericUpDown.Value = new decimal(new int[4]
			{
				10000,
				0,
				0,
				0
			});
			this.filterBandwidthNumericUpDown.ValueChanged += this.filterBandwidthNumericUpDown_ValueChanged;
			this.label1.Anchor = AnchorStyles.Left;
			this.label1.AutoSize = true;
			this.radioTableLayoutPanel.SetColumnSpan(this.label1, 2);
			this.label1.Location = new Point(3, 157);
			this.label1.Name = "label1";
			this.label1.Size = new Size(57, 13);
			this.label1.TabIndex = 11;
			this.label1.Text = "带宽";
			this.label1.TextAlign = ContentAlignment.MiddleLeft;
			this.label5.Anchor = AnchorStyles.Left;
			this.label5.AutoSize = true;
			this.radioTableLayoutPanel.SetColumnSpan(this.label5, 2);
			this.label5.Location = new Point(114, 157);
			this.label5.Name = "label5";
			this.label5.Size = new Size(33, 13);
			this.label5.TabIndex = 12;
			this.label5.Text = "阶数";
			this.label5.TextAlign = ContentAlignment.MiddleLeft;
			this.filterOrderNumericUpDown.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.radioTableLayoutPanel.SetColumnSpan(this.filterOrderNumericUpDown, 2);
			this.filterOrderNumericUpDown.Increment = new decimal(new int[4]
			{
				10,
				0,
				0,
				0
			});
			this.filterOrderNumericUpDown.Location = new Point(114, 173);
			this.filterOrderNumericUpDown.Maximum = new decimal(new int[4]
			{
				9999,
				0,
				0,
				0
			});
			this.filterOrderNumericUpDown.Minimum = new decimal(new int[4]
			{
				10,
				0,
				0,
				0
			});
			this.filterOrderNumericUpDown.Name = "filterOrderNumericUpDown";
			this.filterOrderNumericUpDown.Size = new Size(108, 20);
			this.filterOrderNumericUpDown.TabIndex = 2;
			this.filterOrderNumericUpDown.TextAlign = HorizontalAlignment.Right;
			this.filterOrderNumericUpDown.ThousandsSeparator = true;
			this.filterOrderNumericUpDown.Value = new decimal(new int[4]
			{
				400,
				0,
				0,
				0
			});
			this.filterOrderNumericUpDown.ValueChanged += this.filterOrderNumericUpDown_ValueChanged;
			this.frequencyShiftNumericUpDown.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.radioTableLayoutPanel.SetColumnSpan(this.frequencyShiftNumericUpDown, 3);
			this.frequencyShiftNumericUpDown.Enabled = false;
			this.frequencyShiftNumericUpDown.Font = new Font("Microsoft Sans Serif", 11.25f, FontStyle.Bold, GraphicsUnit.Point, 0);
			this.frequencyShiftNumericUpDown.Increment = new decimal(new int[4]
			{
				10,
				0,
				0,
				0
			});
			this.frequencyShiftNumericUpDown.Location = new Point(56, 103);
			this.frequencyShiftNumericUpDown.Maximum = new decimal(new int[4]
			{
				276447232,
				23283,
				0,
				0
			});
			this.frequencyShiftNumericUpDown.Minimum = new decimal(new int[4]
			{
				276447232,
				23283,
				0,
				-2147483648
			});
			this.frequencyShiftNumericUpDown.Name = "frequencyShiftNumericUpDown";
			this.frequencyShiftNumericUpDown.Size = new Size(166, 24);
			this.frequencyShiftNumericUpDown.TabIndex = 8;
			this.frequencyShiftNumericUpDown.TextAlign = HorizontalAlignment.Right;
			this.frequencyShiftNumericUpDown.ThousandsSeparator = true;
			this.frequencyShiftNumericUpDown.ValueChanged += this.frequencyShiftNumericUpDown_ValueChanged;
			this.filterTypeComboBox.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.radioTableLayoutPanel.SetColumnSpan(this.filterTypeComboBox, 3);
			this.filterTypeComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
			this.filterTypeComboBox.FormattingEnabled = true;
			this.filterTypeComboBox.Items.AddRange(new object[6]
			{
				"汉明窗",
				"布莱克曼窗",
				"布莱克曼-哈里斯 4 项窗",
				"布莱克曼-哈里斯 7 项窗",
				"汉宁-泊松窗",
				"优素福窗"
			});
			this.filterTypeComboBox.Location = new Point(56, 133);
			this.filterTypeComboBox.Name = "filterTypeComboBox";
			this.filterTypeComboBox.Size = new Size(166, 21);
			this.filterTypeComboBox.TabIndex = 3;
			this.filterTypeComboBox.SelectedIndexChanged += this.filterTypeComboBox_SelectedIndexChanged;
			this.label16.Anchor = AnchorStyles.Left;
			this.label16.AutoSize = true;
			this.label16.Location = new Point(3, 137);
			this.label16.Name = "label16";
			this.label16.Size = new Size(29, 13);
			this.label16.TabIndex = 9;
			this.label16.Text = "滤波器";
			this.label16.TextAlign = ContentAlignment.MiddleLeft;
			this.correctIQCheckBox.Anchor = AnchorStyles.Right;
			this.correctIQCheckBox.AutoSize = true;
			this.radioTableLayoutPanel.SetColumnSpan(this.correctIQCheckBox, 2);
			this.correctIQCheckBox.Location = new Point(148, 298);
			this.correctIQCheckBox.Name = "correctIQCheckBox";
			this.correctIQCheckBox.RightToLeft = RightToLeft.Yes;
			this.correctIQCheckBox.Size = new Size(74, 17);
			this.correctIQCheckBox.TabIndex = 11;
			this.correctIQCheckBox.Text = "IQ 校正";
			this.correctIQCheckBox.UseVisualStyleBackColor = true;
			this.correctIQCheckBox.CheckedChanged += this.autoCorrectIQCheckBox_CheckStateChanged;
			this.snapFrequencyCheckBox.Anchor = AnchorStyles.Right;
			this.snapFrequencyCheckBox.AutoSize = true;
			this.radioTableLayoutPanel.SetColumnSpan(this.snapFrequencyCheckBox, 2);
			this.snapFrequencyCheckBox.Location = new Point(23, 273);
			this.snapFrequencyCheckBox.Name = "snapFrequencyCheckBox";
			this.snapFrequencyCheckBox.RightToLeft = RightToLeft.Yes;
			this.snapFrequencyCheckBox.Size = new Size(85, 17);
			this.snapFrequencyCheckBox.TabIndex = 12;
			this.snapFrequencyCheckBox.Text = "对齐网格";
			this.snapFrequencyCheckBox.UseVisualStyleBackColor = true;
			this.snapFrequencyCheckBox.CheckedChanged += this.stepSizeComboBox_SelectedIndexChanged;
			this.lockCarrierCheckBox.Anchor = AnchorStyles.Right;
			this.lockCarrierCheckBox.AutoSize = true;
			this.lockCarrierCheckBox.CheckAlign = ContentAlignment.MiddleRight;
			this.radioTableLayoutPanel.SetColumnSpan(this.lockCarrierCheckBox, 2);
			this.lockCarrierCheckBox.Location = new Point(25, 298);
			this.lockCarrierCheckBox.Name = "lockCarrierCheckBox";
			this.lockCarrierCheckBox.Size = new Size(83, 17);
			this.lockCarrierCheckBox.TabIndex = 13;
			this.lockCarrierCheckBox.Text = "锁定载波";
			this.lockCarrierCheckBox.UseVisualStyleBackColor = true;
			this.lockCarrierCheckBox.CheckedChanged += this.lockCarrierCheckBox_CheckedChanged;
			this.fmStereoCheckBox.Anchor = AnchorStyles.Right;
			this.fmStereoCheckBox.AutoSize = true;
			this.radioTableLayoutPanel.SetColumnSpan(this.fmStereoCheckBox, 2);
			this.fmStereoCheckBox.Enabled = false;
			this.fmStereoCheckBox.Location = new Point(33, 248);
			this.fmStereoCheckBox.Name = "fmStereoCheckBox";
			this.fmStereoCheckBox.RightToLeft = RightToLeft.Yes;
			this.fmStereoCheckBox.Size = new Size(75, 17);
			this.fmStereoCheckBox.TabIndex = 15;
			this.fmStereoCheckBox.Text = "FM 立体声";
			this.fmStereoCheckBox.UseVisualStyleBackColor = true;
			this.fmStereoCheckBox.CheckedChanged += this.fmStereoCheckBox_CheckedChanged;
			this.useAntiFadingCheckBox.Anchor = AnchorStyles.Right;
			this.useAntiFadingCheckBox.AutoSize = true;
			this.useAntiFadingCheckBox.CheckAlign = ContentAlignment.MiddleRight;
			this.radioTableLayoutPanel.SetColumnSpan(this.useAntiFadingCheckBox, 2);
			this.useAntiFadingCheckBox.Location = new Point(29, 321);
			this.useAntiFadingCheckBox.Name = "useAntiFadingCheckBox";
			this.useAntiFadingCheckBox.Size = new Size(79, 17);
			this.useAntiFadingCheckBox.TabIndex = 14;
			this.useAntiFadingCheckBox.Text = "抗衰落";
			this.useAntiFadingCheckBox.UseVisualStyleBackColor = true;
			this.useAntiFadingCheckBox.CheckedChanged += this.useAntiFadingCheckBox_CheckedChanged;
			this.audioCollapsiblePanel.AutoHeight = false;
			this.audioCollapsiblePanel.Content.Controls.Add(this.tableLayoutPanel1);
			this.audioCollapsiblePanel.Content.Location = new Point(0, 24);
			this.audioCollapsiblePanel.Content.Name = "Content";
			this.audioCollapsiblePanel.Content.Size = new Size(224, 136);
			this.audioCollapsiblePanel.Content.TabIndex = 1;
			this.audioCollapsiblePanel.Location = new Point(0, 417);
			this.audioCollapsiblePanel.Name = "audioCollapsiblePanel";
			this.audioCollapsiblePanel.NextPanel = this.agcCollapsiblePanel;
			this.audioCollapsiblePanel.PanelTitle = "音频";
			this.audioCollapsiblePanel.Size = new Size(224, 160);
			this.audioCollapsiblePanel.TabIndex = 2;
			this.tableLayoutPanel1.ColumnCount = 2;
			this.tableLayoutPanel1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
			this.tableLayoutPanel1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
			this.tableLayoutPanel1.Controls.Add(this.label13, 0, 0);
			this.tableLayoutPanel1.Controls.Add(this.sampleRateComboBox, 1, 0);
			this.tableLayoutPanel1.Controls.Add(this.label11, 0, 1);
			this.tableLayoutPanel1.Controls.Add(this.inputDeviceComboBox, 1, 1);
			this.tableLayoutPanel1.Controls.Add(this.label12, 0, 2);
			this.tableLayoutPanel1.Controls.Add(this.outputDeviceComboBox, 1, 2);
			this.tableLayoutPanel1.Controls.Add(this.latencyNumericUpDown, 1, 3);
			this.tableLayoutPanel1.Controls.Add(this.label6, 0, 3);
			this.tableLayoutPanel1.Controls.Add(this.unityGainCheckBox, 0, 4);
			this.tableLayoutPanel1.Controls.Add(this.filterAudioCheckBox, 1, 4);
			this.tableLayoutPanel1.Dock = DockStyle.Fill;
			this.tableLayoutPanel1.Location = new Point(0, 0);
			this.tableLayoutPanel1.Name = "tableLayoutPanel1";
			this.tableLayoutPanel1.RowCount = 5;
			this.tableLayoutPanel1.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			this.tableLayoutPanel1.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel1.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel1.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel1.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel1.Size = new Size(224, 136);
			this.tableLayoutPanel1.TabIndex = 31;
			this.label13.Anchor = AnchorStyles.Left;
			this.label13.AutoSize = true;
			this.label13.Location = new Point(3, 10);
			this.label13.Name = "label13";
			this.label13.Size = new Size(60, 13);
			this.label13.TabIndex = 28;
			this.label13.Text = "采样率";
			this.sampleRateComboBox.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.sampleRateComboBox.FormattingEnabled = true;
			this.sampleRateComboBox.Items.AddRange(new object[14]
			{
				"8 千样本每秒",
				"11点025 千样本每秒",
				"16 千样本每秒",
				"22点05 千样本每秒",
				"24 千样本每秒",
				"32 千样本每秒",
				"44点1 千样本每秒",
				"48 千样本每秒",
				"80 千样本每秒",
				"96 千样本每秒",
				"120 千样本每秒",
				"125 千样本每秒",
				"150 千样本每秒",
				"192 千样本每秒"
			});
			this.sampleRateComboBox.Location = new Point(92, 6);
			this.sampleRateComboBox.Name = "sampleRateComboBox";
			this.sampleRateComboBox.Size = new Size(129, 21);
			this.sampleRateComboBox.TabIndex = 0;
			this.label11.Anchor = AnchorStyles.Left;
			this.label11.AutoSize = true;
			this.label11.Location = new Point(3, 40);
			this.label11.Name = "label11";
			this.label11.Size = new Size(31, 13);
			this.label11.TabIndex = 24;
			this.label11.Text = "输入";
			this.inputDeviceComboBox.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.inputDeviceComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
			this.inputDeviceComboBox.DropDownWidth = 300;
			this.inputDeviceComboBox.FormattingEnabled = true;
			this.inputDeviceComboBox.Location = new Point(92, 36);
			this.inputDeviceComboBox.Name = "inputDeviceComboBox";
			this.inputDeviceComboBox.Size = new Size(129, 21);
			this.inputDeviceComboBox.TabIndex = 1;
			this.label12.Anchor = AnchorStyles.Left;
			this.label12.AutoSize = true;
			this.label12.Location = new Point(3, 67);
			this.label12.Name = "label12";
			this.label12.Size = new Size(39, 13);
			this.label12.TabIndex = 26;
			this.label12.Text = "输出";
			this.outputDeviceComboBox.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.outputDeviceComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
			this.outputDeviceComboBox.DropDownWidth = 300;
			this.outputDeviceComboBox.FormattingEnabled = true;
			this.outputDeviceComboBox.Location = new Point(92, 63);
			this.outputDeviceComboBox.Name = "outputDeviceComboBox";
			this.outputDeviceComboBox.Size = new Size(129, 21);
			this.outputDeviceComboBox.TabIndex = 2;
			this.latencyNumericUpDown.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.latencyNumericUpDown.Location = new Point(92, 90);
			this.latencyNumericUpDown.Maximum = new decimal(new int[4]
			{
				2000,
				0,
				0,
				0
			});
			this.latencyNumericUpDown.Minimum = new decimal(new int[4]
			{
				1,
				0,
				0,
				0
			});
			this.latencyNumericUpDown.Name = "latencyNumericUpDown";
			this.latencyNumericUpDown.Size = new Size(129, 20);
			this.latencyNumericUpDown.TabIndex = 3;
			this.latencyNumericUpDown.TextAlign = HorizontalAlignment.Right;
			this.latencyNumericUpDown.Value = new decimal(new int[4]
			{
				1,
				0,
				0,
				0
			});
			this.label6.Anchor = AnchorStyles.Left;
			this.label6.AutoSize = true;
			this.label6.Location = new Point(3, 93);
			this.label6.Name = "label6";
			this.label6.Size = new Size(67, 13);
			this.label6.TabIndex = 30;
			this.label6.Text = "延迟（毫秒）";
			this.unityGainCheckBox.Anchor = AnchorStyles.Left;
			this.unityGainCheckBox.AutoSize = true;
			this.unityGainCheckBox.Location = new Point(3, 116);
			this.unityGainCheckBox.Name = "unityGainCheckBox";
			this.unityGainCheckBox.Size = new Size(75, 17);
			this.unityGainCheckBox.TabIndex = 4;
			this.unityGainCheckBox.Text = "单位增益";
			this.unityGainCheckBox.UseVisualStyleBackColor = true;
			this.unityGainCheckBox.CheckStateChanged += this.unityGainCheckBox_CheckStateChanged;
			this.filterAudioCheckBox.Anchor = AnchorStyles.Left;
			this.filterAudioCheckBox.AutoSize = true;
			this.filterAudioCheckBox.Location = new Point(92, 116);
			this.filterAudioCheckBox.Name = "filterAudioCheckBox";
			this.filterAudioCheckBox.Size = new Size(78, 17);
			this.filterAudioCheckBox.TabIndex = 5;
			this.filterAudioCheckBox.Text = "音频滤波";
			this.filterAudioCheckBox.UseVisualStyleBackColor = true;
			this.filterAudioCheckBox.CheckedChanged += this.filterAudioCheckBox_CheckStateChanged;
			this.agcCollapsiblePanel.AutoHeight = false;
			this.agcCollapsiblePanel.Content.Controls.Add(this.tableLayoutPanel2);
			this.agcCollapsiblePanel.Content.Location = new Point(0, 24);
			this.agcCollapsiblePanel.Content.Name = "Content";
			this.agcCollapsiblePanel.Content.Size = new Size(224, 106);
			this.agcCollapsiblePanel.Content.TabIndex = 1;
			this.agcCollapsiblePanel.Location = new Point(0, 577);
			this.agcCollapsiblePanel.Name = "agcCollapsiblePanel";
			this.agcCollapsiblePanel.NextPanel = this.fftCollapsiblePanel;
			this.agcCollapsiblePanel.PanelTitle = "自动增益";
			this.agcCollapsiblePanel.Size = new Size(224, 130);
			this.agcCollapsiblePanel.TabIndex = 3;
			this.tableLayoutPanel2.ColumnCount = 2;
			this.tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
			this.tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
			this.tableLayoutPanel2.Controls.Add(this.agcCheckBox, 0, 0);
			this.tableLayoutPanel2.Controls.Add(this.agcSlopeNumericUpDown, 1, 3);
			this.tableLayoutPanel2.Controls.Add(this.agcUseHangCheckBox, 1, 0);
			this.tableLayoutPanel2.Controls.Add(this.label22, 0, 3);
			this.tableLayoutPanel2.Controls.Add(this.label4, 0, 1);
			this.tableLayoutPanel2.Controls.Add(this.agcDecayNumericUpDown, 1, 2);
			this.tableLayoutPanel2.Controls.Add(this.label10, 0, 2);
			this.tableLayoutPanel2.Controls.Add(this.agcThresholdNumericUpDown, 1, 1);
			this.tableLayoutPanel2.Dock = DockStyle.Fill;
			this.tableLayoutPanel2.Location = new Point(0, 0);
			this.tableLayoutPanel2.Name = "tableLayoutPanel2";
			this.tableLayoutPanel2.RowCount = 4;
			this.tableLayoutPanel2.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			this.tableLayoutPanel2.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel2.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Absolute, 20f));
			this.tableLayoutPanel2.Size = new Size(224, 106);
			this.tableLayoutPanel2.TabIndex = 14;
			this.agcCheckBox.Anchor = AnchorStyles.Left;
			this.agcCheckBox.AutoSize = true;
			this.agcCheckBox.Location = new Point(3, 3);
			this.agcCheckBox.Name = "agcCheckBox";
			this.agcCheckBox.Size = new Size(70, 17);
			this.agcCheckBox.TabIndex = 0;
			this.agcCheckBox.Text = "启用自动增益";
			this.agcCheckBox.UseVisualStyleBackColor = true;
			this.agcCheckBox.CheckedChanged += this.agcCheckBox_CheckedChanged;
			this.agcSlopeNumericUpDown.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.agcSlopeNumericUpDown.Location = new Point(92, 83);
			this.agcSlopeNumericUpDown.Maximum = new decimal(new int[4]
			{
				10,
				0,
				0,
				0
			});
			this.agcSlopeNumericUpDown.Name = "agcSlopeNumericUpDown";
			this.agcSlopeNumericUpDown.Size = new Size(129, 20);
			this.agcSlopeNumericUpDown.TabIndex = 4;
			this.agcSlopeNumericUpDown.TextAlign = HorizontalAlignment.Right;
			this.agcSlopeNumericUpDown.Value = new decimal(new int[4]
			{
				10,
				0,
				0,
				0
			});
			this.agcSlopeNumericUpDown.ValueChanged += this.agcSlopeNumericUpDown_ValueChanged;
			this.agcUseHangCheckBox.Anchor = AnchorStyles.Left;
			this.agcUseHangCheckBox.AutoSize = true;
			this.agcUseHangCheckBox.Location = new Point(92, 3);
			this.agcUseHangCheckBox.Name = "agcUseHangCheckBox";
			this.agcUseHangCheckBox.Size = new Size(74, 17);
			this.agcUseHangCheckBox.TabIndex = 1;
			this.agcUseHangCheckBox.Text = "启用保持";
			this.agcUseHangCheckBox.UseVisualStyleBackColor = true;
			this.agcUseHangCheckBox.CheckedChanged += this.agcUseHangCheckBox_CheckedChanged;
			this.label22.Anchor = AnchorStyles.Left;
			this.label22.AutoSize = true;
			this.label22.Location = new Point(3, 86);
			this.label22.Name = "label22";
			this.label22.Size = new Size(56, 13);
			this.label22.TabIndex = 13;
			this.label22.Text = "斜率（分贝）";
			this.label4.Anchor = AnchorStyles.Left;
			this.label4.AutoSize = true;
			this.label4.Location = new Point(3, 32);
			this.label4.Name = "label4";
			this.label4.Size = new Size(76, 13);
			this.label4.TabIndex = 7;
			this.label4.Text = "阈值（分贝）";
			this.agcDecayNumericUpDown.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.agcDecayNumericUpDown.Location = new Point(92, 57);
			this.agcDecayNumericUpDown.Maximum = new decimal(new int[4]
			{
				2000,
				0,
				0,
				0
			});
			this.agcDecayNumericUpDown.Minimum = new decimal(new int[4]
			{
				10,
				0,
				0,
				0
			});
			this.agcDecayNumericUpDown.Name = "agcDecayNumericUpDown";
			this.agcDecayNumericUpDown.Size = new Size(129, 20);
			this.agcDecayNumericUpDown.TabIndex = 3;
			this.agcDecayNumericUpDown.TextAlign = HorizontalAlignment.Right;
			this.agcDecayNumericUpDown.Value = new decimal(new int[4]
			{
				2000,
				0,
				0,
				0
			});
			this.agcDecayNumericUpDown.ValueChanged += this.agcDecayNumericUpDown_ValueChanged;
			this.label10.Anchor = AnchorStyles.Left;
			this.label10.AutoSize = true;
			this.label10.Location = new Point(3, 60);
			this.label10.Name = "label10";
			this.label10.Size = new Size(60, 13);
			this.label10.TabIndex = 11;
			this.label10.Text = "衰减（毫秒）";
			this.agcThresholdNumericUpDown.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.agcThresholdNumericUpDown.Font = new Font("Microsoft Sans Serif", 10f, FontStyle.Bold, GraphicsUnit.Point, 0);
			this.agcThresholdNumericUpDown.Location = new Point(92, 27);
			this.agcThresholdNumericUpDown.Maximum = new decimal(new int[4]);
			this.agcThresholdNumericUpDown.Minimum = new decimal(new int[4]
			{
				80,
				0,
				0,
				-2147483648
			});
			this.agcThresholdNumericUpDown.Name = "agcThresholdNumericUpDown";
			this.agcThresholdNumericUpDown.Size = new Size(129, 23);
			this.agcThresholdNumericUpDown.TabIndex = 2;
			this.agcThresholdNumericUpDown.TextAlign = HorizontalAlignment.Right;
			this.agcThresholdNumericUpDown.ValueChanged += this.agcThresholdNumericUpDown_ValueChanged;
			this.fftCollapsiblePanel.AutoHeight = false;
			this.fftCollapsiblePanel.Content.Controls.Add(this.tableLayoutPanel3);
			this.fftCollapsiblePanel.Content.Location = new Point(0, 24);
			this.fftCollapsiblePanel.Content.Name = "Content";
			this.fftCollapsiblePanel.Content.Size = new Size(224, 484);
			this.fftCollapsiblePanel.Content.TabIndex = 1;
			this.fftCollapsiblePanel.Location = new Point(0, 707);
			this.fftCollapsiblePanel.Name = "fftCollapsiblePanel";
			this.fftCollapsiblePanel.NextPanel = null;
			this.fftCollapsiblePanel.PanelTitle = "频谱显示";
			this.fftCollapsiblePanel.Size = new Size(224, 508);
			this.fftCollapsiblePanel.TabIndex = 4;
			this.tableLayoutPanel3.ColumnCount = 4;
			this.tableLayoutPanel3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
			this.tableLayoutPanel3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 10f));
			this.tableLayoutPanel3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35f));
			this.tableLayoutPanel3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15f));
			this.tableLayoutPanel3.Controls.Add(this.label7, 0, 0);
			this.tableLayoutPanel3.Controls.Add(this.viewComboBox, 1, 0);
			this.tableLayoutPanel3.Controls.Add(this.label8, 0, 1);
			this.tableLayoutPanel3.Controls.Add(this.fftWindowComboBox, 1, 1);
			this.tableLayoutPanel3.Controls.Add(this.label21, 0, 2);
			this.tableLayoutPanel3.Controls.Add(this.fftResolutionComboBox, 1, 2);
			this.tableLayoutPanel3.Controls.Add(this.groupBox1, 0, 7);
			this.tableLayoutPanel3.Controls.Add(this.smoothingGroupBox, 0, 6);
			this.tableLayoutPanel3.Controls.Add(this.markPeaksCheckBox, 0, 5);
			this.tableLayoutPanel3.Controls.Add(this.useTimestampsCheckBox, 0, 4);
			this.tableLayoutPanel3.Controls.Add(this.label14, 2, 4);
			this.tableLayoutPanel3.Controls.Add(this.gradientButton, 3, 4);
			this.tableLayoutPanel3.Controls.Add(this.label3, 0, 3);
			this.tableLayoutPanel3.Controls.Add(this.spectrumStyleComboBox, 1, 3);
			this.tableLayoutPanel3.Dock = DockStyle.Fill;
			this.tableLayoutPanel3.Location = new Point(0, 0);
			this.tableLayoutPanel3.Name = "tableLayoutPanel3";
			this.tableLayoutPanel3.RowCount = 8;
			this.tableLayoutPanel3.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel3.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel3.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel3.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel3.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel3.RowStyles.Add(new RowStyle());
			this.tableLayoutPanel3.RowStyles.Add(new RowStyle(SizeType.Percent, 75f));
			this.tableLayoutPanel3.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));
			this.tableLayoutPanel3.Size = new Size(224, 484);
			this.tableLayoutPanel3.TabIndex = 33;
			this.label7.Anchor = AnchorStyles.Left;
			this.label7.AutoSize = true;
			this.label7.Location = new Point(3, 7);
			this.label7.Name = "label7";
			this.label7.Size = new Size(30, 13);
			this.label7.TabIndex = 12;
			this.label7.Text = "视图";
			this.viewComboBox.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.tableLayoutPanel3.SetColumnSpan(this.viewComboBox, 3);
			this.viewComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
			this.viewComboBox.FormattingEnabled = true;
			this.viewComboBox.Items.AddRange(new object[4]
			{
				"频谱分析仪",
				"瀑布图",
				"两者",
				"无"
			});
			this.viewComboBox.Location = new Point(92, 3);
			this.viewComboBox.Name = "viewComboBox";
			this.viewComboBox.Size = new Size(129, 21);
			this.viewComboBox.TabIndex = 0;
			this.viewComboBox.SelectedIndexChanged += this.viewComboBox_SelectedIndexChanged;
			this.label8.Anchor = AnchorStyles.Left;
			this.label8.AutoSize = true;
			this.label8.Location = new Point(3, 34);
			this.label8.Name = "label8";
			this.label8.Size = new Size(46, 13);
			this.label8.TabIndex = 14;
			this.label8.Text = "窗函数";
			this.fftWindowComboBox.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.tableLayoutPanel3.SetColumnSpan(this.fftWindowComboBox, 3);
			this.fftWindowComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
			this.fftWindowComboBox.FormattingEnabled = true;
			this.fftWindowComboBox.Items.AddRange(new object[7]
			{
				"矩形窗（无）",
				"汉明窗",
				"布莱克曼窗",
				"布莱克曼-哈里斯 4 项窗",
				"布莱克曼-哈里斯 7 项窗",
				"汉宁-泊松窗",
				"优素福窗"
			});
			this.fftWindowComboBox.Location = new Point(92, 30);
			this.fftWindowComboBox.Name = "fftWindowComboBox";
			this.fftWindowComboBox.Size = new Size(129, 21);
			this.fftWindowComboBox.TabIndex = 1;
			this.fftWindowComboBox.SelectedIndexChanged += this.fftWindowComboBox_SelectedIndexChanged;
			this.label21.Anchor = AnchorStyles.Left;
			this.label21.AutoSize = true;
			this.label21.Location = new Point(3, 61);
			this.label21.Name = "label21";
			this.label21.Size = new Size(57, 13);
			this.label21.TabIndex = 18;
			this.label21.Text = "分辨率";
			this.fftResolutionComboBox.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.tableLayoutPanel3.SetColumnSpan(this.fftResolutionComboBox, 3);
			this.fftResolutionComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
			this.fftResolutionComboBox.FormattingEnabled = true;
			this.fftResolutionComboBox.Items.AddRange(new object[14]
			{
				"512",
				"1024",
				"2048",
				"4096",
				"8192",
				"16384",
				"32768",
				"65536",
				"131072",
				"262144",
				"524288",
				"1048576",
				"2097152",
				"4194304"
			});
			this.fftResolutionComboBox.Location = new Point(92, 57);
			this.fftResolutionComboBox.Name = "fftResolutionComboBox";
			this.fftResolutionComboBox.Size = new Size(129, 21);
			this.fftResolutionComboBox.TabIndex = 2;
			this.fftResolutionComboBox.SelectedIndexChanged += this.fftResolutionComboBox_SelectedIndexChanged;
			this.tableLayoutPanel3.SetColumnSpan(this.groupBox1, 4);
			this.groupBox1.Controls.Add(this.tableLayoutPanel5);
			this.groupBox1.Dock = DockStyle.Fill;
			this.groupBox1.Location = new Point(3, 406);
			this.groupBox1.Name = "groupBox1";
			this.groupBox1.Size = new Size(218, 75);
			this.groupBox1.TabIndex = 8;
			this.groupBox1.TabStop = false;
			this.groupBox1.Text = "频谱";
			this.tableLayoutPanel5.ColumnCount = 2;
			this.tableLayoutPanel5.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
			this.tableLayoutPanel5.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
			this.tableLayoutPanel5.Controls.Add(this.label28, 0, 0);
			this.tableLayoutPanel5.Controls.Add(this.fftSpeedTrackBar, 1, 0);
			this.tableLayoutPanel5.Dock = DockStyle.Fill;
			this.tableLayoutPanel5.Location = new Point(3, 16);
			this.tableLayoutPanel5.Name = "tableLayoutPanel5";
			this.tableLayoutPanel5.RowCount = 1;
			this.tableLayoutPanel5.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			this.tableLayoutPanel5.RowStyles.Add(new RowStyle(SizeType.Absolute, 56f));
			this.tableLayoutPanel5.Size = new Size(212, 56);
			this.tableLayoutPanel5.TabIndex = 31;
			this.label28.Anchor = AnchorStyles.Left;
			this.label28.AutoSize = true;
			this.label28.Location = new Point(3, 21);
			this.label28.Name = "label28";
			this.label28.Size = new Size(38, 13);
			this.label28.TabIndex = 29;
			this.label28.Text = "速度";
			this.fftSpeedTrackBar.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.fftSpeedTrackBar.Location = new Point(87, 5);
			this.fftSpeedTrackBar.Maximum = 100;
			this.fftSpeedTrackBar.Minimum = 1;
			this.fftSpeedTrackBar.Name = "fftSpeedTrackBar";
			this.fftSpeedTrackBar.RightToLeftLayout = true;
			this.fftSpeedTrackBar.Size = new Size(122, 45);
			this.fftSpeedTrackBar.TabIndex = 0;
			this.fftSpeedTrackBar.TickFrequency = 10;
			this.fftSpeedTrackBar.TickStyle = TickStyle.Both;
			this.fftSpeedTrackBar.Value = 50;
			this.fftSpeedTrackBar.ValueChanged += this.fftSpeedTrackBar_ValueChanged;
			this.tableLayoutPanel3.SetColumnSpan(this.smoothingGroupBox, 4);
			this.smoothingGroupBox.Controls.Add(this.tableLayoutPanel4);
			this.smoothingGroupBox.Dock = DockStyle.Fill;
			this.smoothingGroupBox.Location = new Point(3, 163);
			this.smoothingGroupBox.Name = "smoothingGroupBox";
			this.smoothingGroupBox.Size = new Size(218, 237);
			this.smoothingGroupBox.TabIndex = 7;
			this.smoothingGroupBox.TabStop = false;
			this.smoothingGroupBox.Text = "平滑";
			this.tableLayoutPanel4.ColumnCount = 2;
			this.tableLayoutPanel4.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
			this.tableLayoutPanel4.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
			this.tableLayoutPanel4.Controls.Add(this.label23, 0, 0);
			this.tableLayoutPanel4.Controls.Add(this.wDecayTrackBar, 1, 3);
			this.tableLayoutPanel4.Controls.Add(this.wAttackTrackBar, 1, 2);
			this.tableLayoutPanel4.Controls.Add(this.label25, 0, 3);
			this.tableLayoutPanel4.Controls.Add(this.sDecayTrackBar, 1, 1);
			this.tableLayoutPanel4.Controls.Add(this.sAttackTrackBar, 1, 0);
			this.tableLayoutPanel4.Controls.Add(this.label24, 0, 1);
			this.tableLayoutPanel4.Controls.Add(this.label26, 0, 2);
			this.tableLayoutPanel4.Dock = DockStyle.Fill;
			this.tableLayoutPanel4.Location = new Point(3, 16);
			this.tableLayoutPanel4.Name = "tableLayoutPanel4";
			this.tableLayoutPanel4.RowCount = 4;
			this.tableLayoutPanel4.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));
			this.tableLayoutPanel4.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));
			this.tableLayoutPanel4.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));
			this.tableLayoutPanel4.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));
			this.tableLayoutPanel4.Size = new Size(212, 218);
			this.tableLayoutPanel4.TabIndex = 27;
			this.label23.Anchor = AnchorStyles.Left;
			this.label23.AutoSize = true;
			this.label23.Location = new Point(3, 20);
			this.label23.Name = "label23";
			this.label23.Size = new Size(48, 13);
			this.label23.TabIndex = 23;
			this.label23.Text = "频谱起音";
			this.wDecayTrackBar.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.wDecayTrackBar.Location = new Point(87, 167);
			this.wDecayTrackBar.Maximum = 50;
			this.wDecayTrackBar.Name = "wDecayTrackBar";
			this.wDecayTrackBar.Size = new Size(122, 45);
			this.wDecayTrackBar.TabIndex = 3;
			this.wDecayTrackBar.TickFrequency = 5;
			this.wDecayTrackBar.TickStyle = TickStyle.Both;
			this.wDecayTrackBar.ValueChanged += this.wDecayTrackBar_ValueChanged;
			this.wAttackTrackBar.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.wAttackTrackBar.Location = new Point(87, 112);
			this.wAttackTrackBar.Maximum = 50;
			this.wAttackTrackBar.Name = "wAttackTrackBar";
			this.wAttackTrackBar.Size = new Size(122, 45);
			this.wAttackTrackBar.TabIndex = 2;
			this.wAttackTrackBar.TickFrequency = 5;
			this.wAttackTrackBar.TickStyle = TickStyle.Both;
			this.wAttackTrackBar.ValueChanged += this.wAttackTrackBar_ValueChanged;
			this.label25.Anchor = AnchorStyles.Left;
			this.label25.AutoSize = true;
			this.label25.Location = new Point(3, 183);
			this.label25.Name = "label25";
			this.label25.Size = new Size(52, 13);
			this.label25.TabIndex = 26;
			this.label25.Text = "瀑布衰减";
			this.sDecayTrackBar.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.sDecayTrackBar.Location = new Point(87, 58);
			this.sDecayTrackBar.Maximum = 50;
			this.sDecayTrackBar.Name = "sDecayTrackBar";
			this.sDecayTrackBar.Size = new Size(122, 45);
			this.sDecayTrackBar.TabIndex = 1;
			this.sDecayTrackBar.TickFrequency = 5;
			this.sDecayTrackBar.TickStyle = TickStyle.Both;
			this.sDecayTrackBar.ValueChanged += this.sDecayTrackBar_ValueChanged;
			this.sAttackTrackBar.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.sAttackTrackBar.Location = new Point(87, 4);
			this.sAttackTrackBar.Maximum = 50;
			this.sAttackTrackBar.Name = "sAttackTrackBar";
			this.sAttackTrackBar.Size = new Size(122, 45);
			this.sAttackTrackBar.TabIndex = 0;
			this.sAttackTrackBar.TickFrequency = 5;
			this.sAttackTrackBar.TickStyle = TickStyle.Both;
			this.sAttackTrackBar.ValueChanged += this.sAttackTrackBar_ValueChanged;
			this.label24.Anchor = AnchorStyles.Left;
			this.label24.AutoSize = true;
			this.label24.Location = new Point(3, 74);
			this.label24.Name = "label24";
			this.label24.Size = new Size(48, 13);
			this.label24.TabIndex = 24;
			this.label24.Text = "频谱衰减";
			this.label26.Anchor = AnchorStyles.Left;
			this.label26.AutoSize = true;
			this.label26.Location = new Point(3, 128);
			this.label26.Name = "label26";
			this.label26.Size = new Size(52, 13);
			this.label26.TabIndex = 25;
			this.label26.Text = "瀑布起音";
			this.markPeaksCheckBox.Anchor = AnchorStyles.Right;
			this.markPeaksCheckBox.AutoSize = true;
			this.markPeaksCheckBox.Location = new Point(3, 140);
			this.markPeaksCheckBox.Name = "markPeaksCheckBox";
			this.markPeaksCheckBox.Size = new Size(83, 17);
			this.markPeaksCheckBox.TabIndex = 6;
			this.markPeaksCheckBox.Text = "标记峰值";
			this.markPeaksCheckBox.UseVisualStyleBackColor = true;
			this.markPeaksCheckBox.CheckedChanged += this.markPeaksCheckBox_CheckedChanged;
			this.useTimestampsCheckBox.Anchor = AnchorStyles.Left;
			this.useTimestampsCheckBox.AutoSize = true;
			this.tableLayoutPanel3.SetColumnSpan(this.useTimestampsCheckBox, 2);
			this.useTimestampsCheckBox.Location = new Point(3, 114);
			this.useTimestampsCheckBox.Name = "useTimestampsCheckBox";
			this.useTimestampsCheckBox.Size = new Size(90, 17);
			this.useTimestampsCheckBox.TabIndex = 4;
			this.useTimestampsCheckBox.Text = "时间标记";
			this.useTimestampsCheckBox.UseVisualStyleBackColor = true;
			this.useTimestampsCheckBox.CheckedChanged += this.useTimestampCheckBox_CheckedChanged;
			this.label14.Anchor = AnchorStyles.Right;
			this.label14.AutoSize = true;
			this.label14.Location = new Point(139, 116);
			this.label14.Name = "label14";
			this.label14.Size = new Size(47, 13);
			this.label14.TabIndex = 16;
			this.label14.Text = "渐变";
			this.gradientButton.Anchor = AnchorStyles.Right;
			this.gradientButton.Location = new Point(197, 111);
			this.gradientButton.Name = "gradientButton";
			this.gradientButton.Size = new Size(24, 23);
			this.gradientButton.TabIndex = 5;
			this.gradientButton.Text = "选择";
			this.gradientButton.UseVisualStyleBackColor = true;
			this.gradientButton.Click += this.gradientButton_Click;
			this.label3.Anchor = AnchorStyles.Left;
			this.label3.AutoSize = true;
			this.label3.Location = new Point(3, 88);
			this.label3.Name = "label3";
			this.label3.Size = new Size(78, 13);
			this.label3.TabIndex = 33;
			this.label3.Text = "频谱样式";
			this.spectrumStyleComboBox.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.tableLayoutPanel3.SetColumnSpan(this.spectrumStyleComboBox, 3);
			this.spectrumStyleComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
			this.spectrumStyleComboBox.FormattingEnabled = true;
			this.spectrumStyleComboBox.Items.AddRange(new object[6]
			{
				"点",
				"简单曲线",
				"实心填充",
				"静态渐变",
				"动态渐变",
				"最大最小值"
			});
			this.spectrumStyleComboBox.Location = new Point(92, 84);
			this.spectrumStyleComboBox.Name = "spectrumStyleComboBox";
			this.spectrumStyleComboBox.Size = new Size(129, 21);
			this.spectrumStyleComboBox.TabIndex = 3;
			this.spectrumStyleComboBox.SelectedIndexChanged += this.spectrumStyleComboBox_SelectedIndexChanged;
			this.fftOffsetTrackBar.Anchor = (AnchorStyles.Top | AnchorStyles.Bottom);
			this.fftOffsetTrackBar.Location = new Point(3, 533);
			this.fftOffsetTrackBar.Maximum = 15;
			this.fftOffsetTrackBar.Name = "fftOffsetTrackBar";
			this.fftOffsetTrackBar.Orientation = Orientation.Vertical;
			this.fftOffsetTrackBar.Size = new Size(45, 154);
			this.fftOffsetTrackBar.TabIndex = 2;
			this.fftOffsetTrackBar.TickStyle = TickStyle.Both;
			this.fftOffsetTrackBar.Scroll += this.fftOffsetTrackBar_Scroll;
			this.fftRangeTrackBar.Anchor = (AnchorStyles.Top | AnchorStyles.Bottom);
			this.fftRangeTrackBar.LargeChange = 10;
			this.fftRangeTrackBar.Location = new Point(3, 356);
			this.fftRangeTrackBar.Maximum = 15;
			this.fftRangeTrackBar.Minimum = 1;
			this.fftRangeTrackBar.Name = "fftRangeTrackBar";
			this.fftRangeTrackBar.Orientation = Orientation.Vertical;
			this.fftRangeTrackBar.Size = new Size(45, 151);
			this.fftRangeTrackBar.TabIndex = 3;
			this.fftRangeTrackBar.TickStyle = TickStyle.Both;
			this.fftRangeTrackBar.Value = 13;
			this.fftRangeTrackBar.Scroll += this.fftRangeTrackBar_Scroll;
			this.audioGainTrackBar.Anchor = (AnchorStyles.Left | AnchorStyles.Right);
			this.audioGainTrackBar.Location = new Point(147, 3);
			this.audioGainTrackBar.Maximum = 60;
			this.audioGainTrackBar.Minimum = 25;
			this.audioGainTrackBar.Name = "audioGainTrackBar";
			this.audioGainTrackBar.Size = new Size(143, 45);
			this.audioGainTrackBar.TabIndex = 4;
			this.audioGainTrackBar.TickFrequency = 5;
			this.audioGainTrackBar.TickStyle = TickStyle.Both;
			this.audioGainTrackBar.Value = 40;
			this.audioGainTrackBar.ValueChanged += this.audioGainTrackBar_ValueChanged;
			this.label17.Anchor = AnchorStyles.None;
			this.label17.AutoSize = true;
			this.label17.Location = new Point(6, 340);
			this.label17.Name = "label17";
			this.label17.Size = new Size(39, 13);
			this.label17.TabIndex = 27;
			this.label17.Text = "范围";
			this.label17.TextAlign = ContentAlignment.MiddleCenter;
			this.scrollPanel.AutoScroll = true;
			this.scrollPanel.Controls.Add(this.controlPanel);
			this.scrollPanel.Dock = DockStyle.Left;
			this.scrollPanel.Location = new Point(10, 61);
			this.scrollPanel.Margin = new Padding(3, 0, 3, 0);
			this.scrollPanel.Name = "scrollPanel";
			this.scrollPanel.Size = new Size(246, 690);
			this.scrollPanel.TabIndex = 1;
			this.rightTableLayoutPanel.AutoSize = true;
			this.rightTableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			this.rightTableLayoutPanel.ColumnCount = 1;
			this.rightTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			this.rightTableLayoutPanel.Controls.Add(this.label2, 0, 6);
			this.rightTableLayoutPanel.Controls.Add(this.label19, 0, 0);
			this.rightTableLayoutPanel.Controls.Add(this.label20, 0, 2);
			this.rightTableLayoutPanel.Controls.Add(this.label17, 0, 4);
			this.rightTableLayoutPanel.Controls.Add(this.fftZoomTrackBar, 0, 1);
			this.rightTableLayoutPanel.Controls.Add(this.fftContrastTrackBar, 0, 3);
			this.rightTableLayoutPanel.Controls.Add(this.fftOffsetTrackBar, 0, 7);
			this.rightTableLayoutPanel.Controls.Add(this.fftRangeTrackBar, 0, 5);
			this.rightTableLayoutPanel.Dock = DockStyle.Right;
			this.rightTableLayoutPanel.Location = new Point(922, 61);
			this.rightTableLayoutPanel.Margin = new Padding(0);
			this.rightTableLayoutPanel.Name = "rightTableLayoutPanel";
			this.rightTableLayoutPanel.RowCount = 8;
			this.rightTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.rightTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));
			this.rightTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.rightTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));
			this.rightTableLayoutPanel.RowStyles.Add(new RowStyle());
			this.rightTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));
			this.rightTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 20f));
			this.rightTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));
			this.rightTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 20f));
			this.rightTableLayoutPanel.Size = new Size(52, 690);
			this.rightTableLayoutPanel.TabIndex = 2;
			this.label2.Anchor = AnchorStyles.None;
			this.label2.AutoSize = true;
			this.label2.Location = new Point(8, 513);
			this.label2.Name = "label2";
			this.label2.Size = new Size(35, 13);
			this.label2.TabIndex = 28;
			this.label2.Text = "偏移";
			this.label2.TextAlign = ContentAlignment.MiddleCenter;
			this.centerPanel.BackColor = Color.Black;
			this.centerPanel.Controls.Add(this.spectrumPanel);
			this.centerPanel.Controls.Add(this.bottomSplitter);
			this.centerPanel.Controls.Add(this.bottomPluginPanel);
			this.centerPanel.Controls.Add(this.topSplitter);
			this.centerPanel.Controls.Add(this.topPluginPanel);
			this.centerPanel.Controls.Add(this.rightSplitter);
			this.centerPanel.Controls.Add(this.leftSplitter);
			this.centerPanel.Controls.Add(this.leftPluginPanel);
			this.centerPanel.Controls.Add(this.rightPluginPanel);
			this.centerPanel.Dock = DockStyle.Fill;
			this.centerPanel.Location = new Point(256, 61);
			this.centerPanel.Margin = new Padding(0);
			this.centerPanel.Name = "centerPanel";
			this.centerPanel.Size = new Size(666, 690);
			this.centerPanel.TabIndex = 3;
			this.spectrumPanel.Controls.Add(this.spectrumSplitter);
			this.spectrumPanel.Controls.Add(this.waterfall);
			this.spectrumPanel.Controls.Add(this.spectrumAnalyzer);
			this.spectrumPanel.Dock = DockStyle.Fill;
			this.spectrumPanel.Location = new Point(4, 4);
			this.spectrumPanel.Name = "spectrumPanel";
			this.spectrumPanel.Size = new Size(658, 682);
			this.spectrumPanel.TabIndex = 38;
			this.spectrumSplitter.BackColor = SystemColors.Control;
			this.spectrumSplitter.Dock = DockStyle.Top;
			this.spectrumSplitter.Location = new Point(0, 324);
			this.spectrumSplitter.MinExtra = 0;
			this.spectrumSplitter.MinSize = 0;
			this.spectrumSplitter.Name = "spectrumSplitter";
			this.spectrumSplitter.Size = new Size(658, 4);
			this.spectrumSplitter.TabIndex = 1;
			this.spectrumSplitter.TabStop = false;
			this.waterfall.Attack = 0.9f;
			this.waterfall.BandType = BandType.Center;
			this.waterfall.CenterFrequency = 0L;
			this.waterfall.Contrast = 0;
			this.waterfall.Decay = 0.5f;
			this.waterfall.DisplayOffset = 0;
			this.waterfall.DisplayRange = 130;
			this.waterfall.Dock = DockStyle.Fill;
			this.waterfall.EnableFilter = true;
			this.waterfall.EnableFilterMove = true;
			this.waterfall.EnableFrequencyMarker = true;
			this.waterfall.EnableHotTracking = true;
			this.waterfall.EnableSideFilterResize = false;
			this.waterfall.FilterBandwidth = 10000;
			this.waterfall.FilterOffset = 0;
			this.waterfall.Frequency = 0L;
			this.waterfall.Location = new Point(0, 324);
			this.waterfall.Name = "waterfall";
			this.waterfall.Size = new Size(658, 358);
			this.waterfall.SpectrumWidth = 48000;
			this.waterfall.StepSize = 0;
			this.waterfall.TabIndex = 0;
			this.waterfall.TimestampInterval = 100;
			this.waterfall.UseSmoothing = true;
			this.waterfall.UseSnap = false;
			this.waterfall.UseTimestamps = false;
			this.waterfall.Zoom = 0;
			this.waterfall.FrequencyChanged += this.panview_FrequencyChanged;
			this.waterfall.CenterFrequencyChanged += this.panview_CenterFrequencyChanged;
			this.waterfall.BandwidthChanged += this.panview_BandwidthChanged;
			this.waterfall.CustomPaint += this.waterfall_CustomPaint;
			this.spectrumAnalyzer.Attack = 0.9f;
			this.spectrumAnalyzer.BandType = BandType.Center;
			this.spectrumAnalyzer.CenterFrequency = 0L;
			this.spectrumAnalyzer.Contrast = 0;
			this.spectrumAnalyzer.Decay = 0.3f;
			this.spectrumAnalyzer.DisplayOffset = 0;
			this.spectrumAnalyzer.DisplayRange = 130;
			this.spectrumAnalyzer.Dock = DockStyle.Top;
			this.spectrumAnalyzer.EnableFilter = true;
			this.spectrumAnalyzer.EnableFilterMove = true;
			this.spectrumAnalyzer.EnableFrequencyMarker = true;
			this.spectrumAnalyzer.EnableHotTracking = true;
			this.spectrumAnalyzer.EnableSideFilterResize = false;
			this.spectrumAnalyzer.EnableSNR = true;
			this.spectrumAnalyzer.FilterBandwidth = 10000;
			this.spectrumAnalyzer.FilterOffset = 100;
			this.spectrumAnalyzer.Frequency = 0L;
			this.spectrumAnalyzer.Location = new Point(0, 0);
			this.spectrumAnalyzer.MarkPeaks = false;
			this.spectrumAnalyzer.Name = "spectrumAnalyzer";
			this.spectrumAnalyzer.Size = new Size(658, 324);
			this.spectrumAnalyzer.SpectrumStyle = SpectrumStyle.StaticGradient;
			this.spectrumAnalyzer.SpectrumWidth = 48000;
			this.spectrumAnalyzer.StatusText = null;
			this.spectrumAnalyzer.StepSize = 1000;
			this.spectrumAnalyzer.TabIndex = 0;
			this.spectrumAnalyzer.UseSmoothing = true;
			this.spectrumAnalyzer.UseSnap = false;
			this.spectrumAnalyzer.UseStepSizeForDisplay = false;
			this.spectrumAnalyzer.Zoom = 0;
			this.spectrumAnalyzer.FrequencyChanged += this.panview_FrequencyChanged;
			this.spectrumAnalyzer.CenterFrequencyChanged += this.panview_CenterFrequencyChanged;
			this.spectrumAnalyzer.BandwidthChanged += this.panview_BandwidthChanged;
			this.spectrumAnalyzer.CustomPaint += this.spectrumAnalyzer_CustomPaint;
			this.spectrumAnalyzer.BackgroundCustomPaint += this.spectrumAnalyzer_BackgroundCustomPaint;
			this.bottomSplitter.BackColor = SystemColors.Control;
			this.bottomSplitter.Dock = DockStyle.Bottom;
			this.bottomSplitter.Location = new Point(4, 686);
			this.bottomSplitter.MinSize = 0;
			this.bottomSplitter.Name = "bottomSplitter";
			this.bottomSplitter.Size = new Size(658, 4);
			this.bottomSplitter.TabIndex = 42;
			this.bottomSplitter.TabStop = false;
			this.bottomSplitter.SplitterMoved += this.pluginSplitter_SplitterMoved;
			this.bottomPluginPanel.BackColor = SystemColors.Control;
			this.bottomPluginPanel.ColumnCount = 1;
			this.bottomPluginPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			this.bottomPluginPanel.Dock = DockStyle.Bottom;
			this.bottomPluginPanel.Location = new Point(4, 690);
			this.bottomPluginPanel.Margin = new Padding(0);
			this.bottomPluginPanel.Name = "bottomPluginPanel";
			this.bottomPluginPanel.RowCount = 1;
			this.bottomPluginPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			this.bottomPluginPanel.Size = new Size(658, 0);
			this.bottomPluginPanel.TabIndex = 41;
			this.topSplitter.BackColor = SystemColors.Control;
			this.topSplitter.Dock = DockStyle.Top;
			this.topSplitter.Location = new Point(4, 0);
			this.topSplitter.MinSize = 0;
			this.topSplitter.Name = "topSplitter";
			this.topSplitter.Size = new Size(658, 4);
			this.topSplitter.TabIndex = 40;
			this.topSplitter.TabStop = false;
			this.topSplitter.SplitterMoved += this.pluginSplitter_SplitterMoved;
			this.topPluginPanel.BackColor = SystemColors.Control;
			this.topPluginPanel.ColumnCount = 1;
			this.topPluginPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			this.topPluginPanel.Dock = DockStyle.Top;
			this.topPluginPanel.Location = new Point(4, 0);
			this.topPluginPanel.Margin = new Padding(0);
			this.topPluginPanel.Name = "topPluginPanel";
			this.topPluginPanel.RowCount = 1;
			this.topPluginPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			this.topPluginPanel.Size = new Size(658, 0);
			this.topPluginPanel.TabIndex = 39;
			this.rightSplitter.BackColor = SystemColors.Control;
			this.rightSplitter.Dock = DockStyle.Right;
			this.rightSplitter.Location = new Point(662, 0);
			this.rightSplitter.MinSize = 0;
			this.rightSplitter.Name = "rightSplitter";
			this.rightSplitter.Size = new Size(4, 690);
			this.rightSplitter.TabIndex = 37;
			this.rightSplitter.TabStop = false;
			this.rightSplitter.SplitterMoved += this.pluginSplitter_SplitterMoved;
			this.leftSplitter.BackColor = SystemColors.Control;
			this.leftSplitter.Location = new Point(0, 0);
			this.leftSplitter.MinSize = 0;
			this.leftSplitter.Name = "leftSplitter";
			this.leftSplitter.Size = new Size(4, 690);
			this.leftSplitter.TabIndex = 36;
			this.leftSplitter.TabStop = false;
			this.leftSplitter.SplitterMoved += this.pluginSplitter_SplitterMoved;
			this.leftPluginPanel.BackColor = SystemColors.Control;
			this.leftPluginPanel.ColumnCount = 1;
			this.leftPluginPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			this.leftPluginPanel.Dock = DockStyle.Left;
			this.leftPluginPanel.Location = new Point(0, 0);
			this.leftPluginPanel.Margin = new Padding(0);
			this.leftPluginPanel.Name = "leftPluginPanel";
			this.leftPluginPanel.RowCount = 1;
			this.leftPluginPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			this.leftPluginPanel.Size = new Size(0, 690);
			this.leftPluginPanel.TabIndex = 1;
			this.rightPluginPanel.BackColor = SystemColors.Control;
			this.rightPluginPanel.ColumnCount = 1;
			this.rightPluginPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			this.rightPluginPanel.Dock = DockStyle.Right;
			this.rightPluginPanel.Location = new Point(666, 0);
			this.rightPluginPanel.Margin = new Padding(0);
			this.rightPluginPanel.Name = "rightPluginPanel";
			this.rightPluginPanel.RowCount = 1;
			this.rightPluginPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			this.rightPluginPanel.Size = new Size(0, 690);
			this.rightPluginPanel.TabIndex = 3;
			this.settingsTableLayoutPanel.ColumnCount = 8;
			this.settingsTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
			this.settingsTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
			this.settingsTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
			this.settingsTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
			this.settingsTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
			this.settingsTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
			this.settingsTableLayoutPanel.ColumnStyles.Add(new ColumnStyle());
			this.settingsTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			this.settingsTableLayoutPanel.Controls.Add(this.playStopButton, 1, 0);
			this.settingsTableLayoutPanel.Controls.Add(this.configureSourceButton, 2, 0);
			this.settingsTableLayoutPanel.Controls.Add(this.toggleMenuButton, 0, 0);
			this.settingsTableLayoutPanel.Controls.Add(this.muteButton, 3, 0);
			this.settingsTableLayoutPanel.Controls.Add(this.audioGainTrackBar, 4, 0);
			this.settingsTableLayoutPanel.Controls.Add(this.vfoFrequencyEdit, 5, 0);
			this.settingsTableLayoutPanel.Controls.Add(this.tuningStyleButton, 6, 0);
			this.settingsTableLayoutPanel.Controls.Add(this.logoPictureBox, 7, 0);
			this.settingsTableLayoutPanel.Dock = DockStyle.Top;
			this.settingsTableLayoutPanel.Location = new Point(10, 10);
			this.settingsTableLayoutPanel.Margin = new Padding(0);
			this.settingsTableLayoutPanel.Name = "settingsTableLayoutPanel";
			this.settingsTableLayoutPanel.RowCount = 1;
			this.settingsTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			this.settingsTableLayoutPanel.Size = new Size(964, 51);
			this.settingsTableLayoutPanel.TabIndex = 0;
			this.playStopButton.Anchor = AnchorStyles.None;
			this.playStopButton.FlatAppearance.BorderSize = 0;
			this.playStopButton.FlatStyle = FlatStyle.Flat;
			this.playStopButton.Image = Resources.sdr_start;
			this.playStopButton.Location = new Point(39, 10);
			this.playStopButton.Name = "playStopButton";
			this.playStopButton.Size = new Size(30, 30);
			this.playStopButton.TabIndex = 1;
			this.playStopButton.Click += this.playStopButton_Click;
			this.configureSourceButton.Anchor = AnchorStyles.None;
			this.configureSourceButton.FlatAppearance.BorderSize = 0;
			this.configureSourceButton.FlatStyle = FlatStyle.Flat;
			this.configureSourceButton.Image = Resources.config_gear;
			this.configureSourceButton.Location = new Point(75, 12);
			this.configureSourceButton.Name = "configureSourceButton";
			this.configureSourceButton.Size = new Size(30, 26);
			this.configureSourceButton.TabIndex = 2;
			this.configureSourceButton.UseVisualStyleBackColor = true;
			this.configureSourceButton.Click += this.frontendGuiButton_Click;
			this.toggleMenuButton.Anchor = AnchorStyles.None;
			this.toggleMenuButton.FlatAppearance.BorderSize = 0;
			this.toggleMenuButton.FlatStyle = FlatStyle.Flat;
			this.toggleMenuButton.Image = Resources.toggle_menu;
			this.toggleMenuButton.Location = new Point(3, 10);
			this.toggleMenuButton.Name = "toggleMenuButton";
			this.toggleMenuButton.Size = new Size(30, 30);
			this.toggleMenuButton.TabIndex = 6;
			this.toggleMenuButton.Click += this.toggleMenuButton_Click;
			this.muteButton.Anchor = AnchorStyles.None;
			this.muteButton.FlatAppearance.BorderSize = 0;
			this.muteButton.FlatStyle = FlatStyle.Flat;
			this.muteButton.Image = Resources.audio_unmuted;
			this.muteButton.Location = new Point(111, 10);
			this.muteButton.Name = "muteButton";
			this.muteButton.Size = new Size(30, 30);
			this.muteButton.TabIndex = 3;
			this.muteButton.UseVisualStyleBackColor = true;
			this.muteButton.Click += this.muteButton_Click;
			this.vfoFrequencyEdit.Anchor = AnchorStyles.Left;
			this.vfoFrequencyEdit.AutoSize = true;
			this.vfoFrequencyEdit.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			this.vfoFrequencyEdit.BackColor = Color.Transparent;
			this.vfoFrequencyEdit.DisableFrequencyEvents = false;
			this.vfoFrequencyEdit.Frequency = 0L;
			this.vfoFrequencyEdit.Location = new Point(296, 13);
			this.vfoFrequencyEdit.Name = "vfoFrequencyEdit";
			this.vfoFrequencyEdit.Size = new Size(274, 25);
			this.vfoFrequencyEdit.StepSize = 0;
			this.vfoFrequencyEdit.TabIndex = 0;
			this.vfoFrequencyEdit.FrequencyChanged += this.vfoFrequencyEdit_FrequencyChanged;
			this.vfoFrequencyEdit.FrequencyChanging += this.vfoFrequencyEdit_FrequencyChanging;
			this.tuningStyleButton.Anchor = AnchorStyles.Left;
			this.tuningStyleButton.FlatAppearance.BorderSize = 0;
			this.tuningStyleButton.FlatStyle = FlatStyle.Flat;
			this.tuningStyleButton.Image = Resources.free_tuning;
			this.tuningStyleButton.Location = new Point(576, 10);
			this.tuningStyleButton.Name = "tuningStyleButton";
			this.tuningStyleButton.Size = new Size(30, 30);
			this.tuningStyleButton.TabIndex = 5;
			this.tuningStyleButton.Click += this.centerButton_Click;
			this.logoPictureBox.Anchor = AnchorStyles.Right;
			this.logoPictureBox.Cursor = Cursors.Hand;
			//this.logoPictureBox.Image = (Image)componentResourceManager.GetObject("logoPictureBox.Image");
			this.logoPictureBox.Location = new Point(842, 3);
			this.logoPictureBox.Name = "logoPictureBox";
			this.logoPictureBox.Size = new Size(119, 45);
			this.logoPictureBox.SizeMode = PictureBoxSizeMode.Zoom;
			this.logoPictureBox.TabIndex = 7;
			this.logoPictureBox.TabStop = false;
			this.logoPictureBox.Click += this.logoPictureBox_Click;
			this.menuSpacerPanel.Dock = DockStyle.Left;
			this.menuSpacerPanel.Location = new Point(256, 61);
			this.menuSpacerPanel.Name = "menuSpacerPanel";
			this.menuSpacerPanel.Size = new Size(3, 690);
			this.menuSpacerPanel.TabIndex = 4;
			base.AutoScaleDimensions = new SizeF(96f, 96f);
			base.AutoScaleMode = AutoScaleMode.Dpi;
			base.ClientSize = new Size(984, 761);
			base.Controls.Add(this.menuSpacerPanel);
			base.Controls.Add(this.centerPanel);
			base.Controls.Add(this.rightTableLayoutPanel);
			base.Controls.Add(this.scrollPanel);
			base.Controls.Add(this.settingsTableLayoutPanel);
			base.KeyPreview = true;
			base.Name = "MainForm";
			base.Padding = new Padding(10);
			base.SizeGripStyle = SizeGripStyle.Show;
			base.StartPosition = FormStartPosition.Manual;
			this.Text = "SDR#";
			base.Closing += this.MainForm_Closing;
			base.Load += this.MainForm_Load;
			base.Move += this.MainForm_Move;
			base.Resize += this.MainForm_Resize;
			((ISupportInitialize)this.fftContrastTrackBar).EndInit();
			((ISupportInitialize)this.fftZoomTrackBar).EndInit();
			this.controlPanel.ResumeLayout(false);
			this.sourceCollapsiblePanel.Content.ResumeLayout(false);
			this.sourceCollapsiblePanel.Content.PerformLayout();
			this.sourceCollapsiblePanel.ResumeLayout(false);
			this.sourceTableLayoutPanel.ResumeLayout(false);
			this.radioCollapsiblePanel.Content.ResumeLayout(false);
			this.radioCollapsiblePanel.ResumeLayout(false);
			this.radioTableLayoutPanel.ResumeLayout(false);
			this.radioTableLayoutPanel.PerformLayout();
			this.tableLayoutPanel7.ResumeLayout(false);
			this.tableLayoutPanel7.PerformLayout();
			((ISupportInitialize)this.cwShiftNumericUpDown).EndInit();
			((ISupportInitialize)this.squelchNumericUpDown).EndInit();
			((ISupportInitialize)this.filterBandwidthNumericUpDown).EndInit();
			((ISupportInitialize)this.filterOrderNumericUpDown).EndInit();
			((ISupportInitialize)this.frequencyShiftNumericUpDown).EndInit();
			this.audioCollapsiblePanel.Content.ResumeLayout(false);
			this.audioCollapsiblePanel.ResumeLayout(false);
			this.tableLayoutPanel1.ResumeLayout(false);
			this.tableLayoutPanel1.PerformLayout();
			((ISupportInitialize)this.latencyNumericUpDown).EndInit();
			this.agcCollapsiblePanel.Content.ResumeLayout(false);
			this.agcCollapsiblePanel.ResumeLayout(false);
			this.tableLayoutPanel2.ResumeLayout(false);
			this.tableLayoutPanel2.PerformLayout();
			((ISupportInitialize)this.agcSlopeNumericUpDown).EndInit();
			((ISupportInitialize)this.agcDecayNumericUpDown).EndInit();
			((ISupportInitialize)this.agcThresholdNumericUpDown).EndInit();
			this.fftCollapsiblePanel.Content.ResumeLayout(false);
			this.fftCollapsiblePanel.ResumeLayout(false);
			this.tableLayoutPanel3.ResumeLayout(false);
			this.tableLayoutPanel3.PerformLayout();
			this.groupBox1.ResumeLayout(false);
			this.tableLayoutPanel5.ResumeLayout(false);
			this.tableLayoutPanel5.PerformLayout();
			((ISupportInitialize)this.fftSpeedTrackBar).EndInit();
			this.smoothingGroupBox.ResumeLayout(false);
			this.tableLayoutPanel4.ResumeLayout(false);
			this.tableLayoutPanel4.PerformLayout();
			((ISupportInitialize)this.wDecayTrackBar).EndInit();
			((ISupportInitialize)this.wAttackTrackBar).EndInit();
			((ISupportInitialize)this.sDecayTrackBar).EndInit();
			((ISupportInitialize)this.sAttackTrackBar).EndInit();
			((ISupportInitialize)this.fftOffsetTrackBar).EndInit();
			((ISupportInitialize)this.fftRangeTrackBar).EndInit();
			((ISupportInitialize)this.audioGainTrackBar).EndInit();
			this.scrollPanel.ResumeLayout(false);
			this.scrollPanel.PerformLayout();
			this.rightTableLayoutPanel.ResumeLayout(false);
			this.rightTableLayoutPanel.PerformLayout();
			this.centerPanel.ResumeLayout(false);
			this.spectrumPanel.ResumeLayout(false);
			this.settingsTableLayoutPanel.ResumeLayout(false);
			this.settingsTableLayoutPanel.PerformLayout();
			((ISupportInitialize)this.logoPictureBox).EndInit();
			base.ResumeLayout(false);
			base.PerformLayout();
		}

		private AccessibilityAnnouncer _accessibilityAnnouncer;

		// 频谱朗读：是否处于频谱区（F6 切换），以及虚拟光标当前所在频率（Hz）。
		// 不移动真实焦点，因此不影响启动标题朗读、Tab 序与各控件的方向键行为。
		private bool _spectrumReaderActive;

		private long _spectrumCursorFrequency;

		// 采样路径提示：只在正交/直采之间翻转时念一次。null 表示还没有基准值，
		// 首次调频率不提示，避免一启动就多念一句。
		private bool? _lastDirectSamplingState;

		// 瀑布朗读：进入时冻结一份只读快照，F5 显式刷新。
		private bool _waterfallReaderActive;

		private WaterfallSnapshot _waterfallSnapshot;

		private long _waterfallCursorFrequency;

		private int _waterfallFrameIndex;

		private DateTime _lastSpectrumLevelUpdate = DateTime.MinValue;

		// 操作提示（"按哪个键"这类说明）本次运行只念一次，之后只念状态与数值。
		// 已念过的提示记在这里；进程重启后自然清空，等于"每次进软件重新提示一遍"。
		private readonly HashSet<string> _spokenHints = new HashSet<string>();

		// 到波段边界的提示状态：记下已经提示过的方向与时刻（TickCount）。
		// 0 表示这一轮还没提示过。频率一旦真的变化就清掉，下次再顶到边界会重新提示。
		private int _tuneEdgeHintDir;

		private int _tuneEdgeHintTick;

		// 裸方向键触发的播报必须整体延后：读屏软件自己处理方向键时，会在语音开始约 250ms 处
		// 把语音掐断，听感上等于"按了没反应"。取 300ms 留余量。依据见
		// AccessibilityAnnouncer.AnnounceDelayed 的注释（P1.5 切位播报结论）。
		// 只给「裸方向键」用（目前仅频谱光标）。组合键走 ShortcutAnnounceDelayMs，
		// 别再往这里加调用点——带了 300ms 会白等。
		private const int SpectrumKeyDelayMs = 300;

		// 组合键连续操作的播报合并窗口：调谐、频率步进、射频增益、收藏跳转。
		// 这几个键都带修饰键（Ctrl+Shift 或不带方向键），读屏不接管，
		// 不需要 SpectrumKeyDelayMs 那 300ms 避险余量。但不能设成 0——
		// AnnounceDelayed 靠“每次按键重置定时器”把按住键的连发合并成一句，
		// 设 0 就变成每 30 毫秒念一条，反而盖住弱信号。
		private const int ShortcutAnnounceDelayMs = 150;

		private const int WaterfallKeyDelayMs = 300;

		// 到波段边界后，同一方向按住不放只提示一次；隔了这么久才按才重新提示，
		// 免得按住十几秒时反复念“到头”。
		private const int TuneEdgeHintHoldMs = 8000;

		private const int WaterfallTrendFrames = 8;

		private const int WaterfallTrendDeadband = 12;

		// 判断"这一格有没有信号"的门槛：比底噪高多少分贝。
		// 8 分贝约为瀑布图上刚能看见一条线，25 分贝是广播级强信号。
		// 现场可调：门槛是最需要边听边试的量，硬编码一次就要重编译一轮。
		// 改 A11y.WeakSignalDb 后重启程序生效，不必重新编译。
		// 1.8.59 起不再是 readonly：Ctrl+Shift+7 / 8 现场减一 / 加一，立刻生效并写回配置，
		// 扫描、信号列表、巡听、电平分级读的都是这两个字段，改一处全场跟着走。
		private static float WeakSignalDb = Utils.GetIntSetting("A11y.WeakSignalDb", 8);

		// 同上：A11y.StrongSignalDb 可现场改，默认 25。
		private static float StrongSignalDb = Utils.GetIntSetting("A11y.StrongSignalDb", 25);

		// 现场可调的范围：低于 2 分贝会把底噪毛刺当信号，高于 30 分贝正常电台也会被漏掉。
		private const int WeakSignalDbMin = 2;

		private const int WeakSignalDbMax = 30;

		// 强信号门槛与弱门限的固定差值（默认 8 与 25）。按键只调弱门限，强门槛跟着平移，
		// 不会出现「强」比「弱」还低的倒挂分级。
		private const int StrongSignalDbGap = 17;

		// 门限撞墙播报防抖，与滤波器阶数、PPM 同一套：按住键时系统每 30 毫秒补发一次，
		// 同方向 800 毫秒内的重复撞墙不再出声。
		private const int ThresholdWallRepeatMs = 800;

		private string _thresholdWallKey;

		private DateTime _thresholdWallAt;

		// 全局按键过滤器：在焦点控件处理之前截获频谱区／瀑布区按键。
		private MainForm.SpectrumKeyFilter _spectrumKeyFilter;

		private DateTime _lastZdsrRetry = DateTime.MinValue;

		// 启动焦点是否已经收回到窗体本身，避免每次激活都抢焦点。
		private bool _initialFocusCleared;

		// 启动即接收：让程序一打开就出声，读屏用户不必先摸到工具栏的"开始"按钮。
		// 用一次性定时器延后执行，让窗口标题先念完，避免两段语音互相打断。
		private System.Windows.Forms.Timer _autoStartTimer;

		// 开流之后再等一会儿的"开好了"播报，用来确认这一段到底有没有信号。
		private System.Windows.Forms.Timer _autoStartReportTimer;

		// 上次运行留下的崩溃记录提示（1.8.60）：启动时取一次，拼进启动播报里，念过就清空。
		private string _startupCrashNotice;

		public MainForm()
		{
			this._hookManager = new HookManager();
			this._hookManager.RegisterStreamHook(this._iqBalancerProcessor, ProcessorType.RawIQ);
			this._streamControl = new StreamControl(this._hookManager);
			this.InstallWatchdog();
			this.InstallDeviceWatcher();
			this._vfo = new Vfo(this._hookManager);
			this._sharpControlProxy = new SharpControlProxy(this);
			this.InitializeComponent();
			this.InitializeGUI();
			this.InitializeAccessibility();
			this.InstallAudioRecorder();
			this.NotifyStorageWarnings();
		}

		/// <summary>
		/// P1-10：无障碍初始化。任何失败都静默降级，不弹框、不打断用户。
		/// 播报走争渡通道，不可用时由 AccessibilityAnnouncer 自动回退标准无障碍事件。
		/// </summary>
		private void InitializeAccessibility()
		{
			this._accessibilityAnnouncer = new AccessibilityAnnouncer(this.vfoFrequencyEdit);
			this.vfoFrequencyEdit.Announcer = this._accessibilityAnnouncer;
			this.vfoFrequencyEdit.AccessibleName = "频率 " + this._accessibilityAnnouncer.FormatFrequency(this.vfoFrequencyEdit.Frequency);
			this.vfoFrequencyEdit.AccessibleDescription = "上下光标调整数值，左右光标切换位，空格朗读，回车确认，Tab 移出";
			// P1.5：把配置里的可访问角色与切位播报延迟注入频率控件。
			// 只影响争渡如何对待方向键，不改变控件任何既有交互。
			// 必须写全限定名：此处 FrequencyEdit 会被优先解析为命名空间（CS0234）。
			SDRSharp.FrequencyEdit.FrequencyEdit.RoleOverride = this._accessibilityAnnouncer.RoleOverride;
			SDRSharp.FrequencyEdit.FrequencyEdit.PositionDelayMs = this._accessibilityAnnouncer.PositionDelayMs;
			// 短播报期间临时替换的角色，用来压掉读屏软件在名称后附加的角色名。
			SDRSharp.FrequencyEdit.FrequencyEdit.ShortAnnounceRole = this._accessibilityAnnouncer.ShortAnnounceRole;
			SDRSharp.FrequencyEdit.FrequencyEdit.DropRoleOnFocus = this._accessibilityAnnouncer.DropRoleOnFocus;
			SDRSharp.FrequencyEdit.FrequencyEdit.FocusReadDescription = this._accessibilityAnnouncer.FocusReadDescription;
			// 首次进入提示：本次运行内只念一次，之后 Tab 回来不再重复。
			SDRSharp.FrequencyEdit.FrequencyEdit.FirstFocusHint = this._accessibilityAnnouncer.FirstFocusHint;
			ZdsrSpeech.TryInitialize();
			// 键盘层先挂：消息过滤器与 KeyDown 兜底都在 WireSpectrumReader 里。
			// 原先它是下面这段 try 的最后一句，命名环节任何一处抛异常都会让键盘层挂不上，
			// 表现成「所有快捷键失灵」，而且一个字的日志都没有。
			this.WireSpectrumReader();
			this.ApplyControlAccessibleNames();
			this.UpdateBandwidthAccessibleDescription();
			this.filterBandwidthNumericUpDown.KeyDown -= this.filterBandwidthNumericUpDown_UserInput;
			this.filterBandwidthNumericUpDown.MouseDown -= this.filterBandwidthNumericUpDown_UserInput;
			this.filterBandwidthNumericUpDown.MouseWheel -= this.filterBandwidthNumericUpDown_UserInput;
			this.filterBandwidthNumericUpDown.KeyDown += this.filterBandwidthNumericUpDown_UserInput;
			this.filterBandwidthNumericUpDown.MouseDown += this.filterBandwidthNumericUpDown_UserInput;
			this.filterBandwidthNumericUpDown.MouseWheel += this.filterBandwidthNumericUpDown_UserInput;
			this.ApplySpeechFrequencyResolution();
			base.Activated += this.MainForm_Activated;
			// 播报器已就绪，从这一刻起音频增益才能按当前解调模式换算并应用。
			this._audioGainPipelineReady = true;
			this.ApplyAudioGainForCurrentDetector();
		}

		/// <summary>coarse 档使用的粗粒度：念到 0.1 兆赫，与旧版行为一致。</summary>
		private const long CoarseSpeechResolutionHz = 100000L;

		/// <summary>
		/// 频率播报精度：auto 档按频率量级自适应（中波念到百赫，调频念到一万赫），
		/// coarse 档回到旧的 0.1 兆赫，fine 档由 F2 与直达确认单独使用。
		/// 只影响播报；VFO 实际频率、步进、对齐网格都不变。
		/// </summary>
		private void ApplySpeechFrequencyResolution()
		{
			if (this._accessibilityAnnouncer == null)
			{
				return;
			}
			// 精度模式由播报器按 A11y.FrequencyPrecision 自己决定（auto 按量级自适应）。
			// 这里只交粗粒度兜底值：coarse 档仍按 0.1 兆赫念，行为与旧版一字不差。
			this._accessibilityAnnouncer.FrequencyResolutionHz = MainForm.CoarseSpeechResolutionHz;
		}

		/// <summary>
		/// P2：集中给界面控件补中文可访问名称。
		/// 只写 AccessibleName / AccessibleDescription，不改控件文字、尺寸与事件，布局零影响。
		/// 三处状态型按钮（开始停止、静音、调谐方式）不在这里定名，由各自的刷新方法随状态设置。
		/// 整体包在 try 里：任一控件缺失只跳过命名，不阻断启动——与 P1-10 的静默降级原则一致。
		/// </summary>
		private void ApplyControlAccessibleNames()
		{
			try
			{
				// 顶部工具栏（开始停止按钮只给初始名，播放状态变化时由 StartRadio / StopRadio 改写）
				this.playStopButton.AccessibleName = "开始";
				this.toggleMenuButton.AccessibleName = "菜单";
				this.configureSourceButton.AccessibleName = "配置信号源";
				// 音量滑块的名称与说明统一由 ConfigureSliderSpeech 设置（见文件末尾）。
				// 左侧设置区
				this.iqSourceComboBox.AccessibleName = "信号源";
				this.sampleRateComboBox.AccessibleName = "采样率";
				this.inputDeviceComboBox.AccessibleName = "输入设备";
				this.outputDeviceComboBox.AccessibleName = "输出设备";
				// 解调模式：界面保留国际通用缩写，朗读补中文
				this.amRadioButton.AccessibleName = "AM 调幅";
				this.nfmRadioButton.AccessibleName = "NFM 窄带调频";
				this.lsbRadioButton.AccessibleName = "LSB 下边带";
				this.usbRadioButton.AccessibleName = "USB 上边带";
				this.wfmRadioButton.AccessibleName = "WFM 宽带调频";
				this.dsbRadioButton.AccessibleName = "DSB 双边带";
				this.cwRadioButton.AccessibleName = "CW 等幅报";
				this.rawRadioButton.AccessibleName = "RAW 原始采样";
				this.tableLayoutPanel7.AccessibleName = "解调模式";
				// 滤波器与解调相关
				this.filterTypeComboBox.AccessibleName = "滤波器类型";
				this.filterBandwidthNumericUpDown.AccessibleName = "带宽";
				this.UpdateBandwidthAccessibleDescription();
				this.filterOrderNumericUpDown.AccessibleName = "滤波器阶数";
				this.useSquelchCheckBox.AccessibleName = "启用静噪";
				this.squelchNumericUpDown.AccessibleName = "静噪阈值";
				this.UpdateSquelchAccessibleDescription();
				this.stepSizeComboBox.AccessibleName = "步进";
				this.frequencyShiftCheckBox.AccessibleName = "频移开关";
				this.frequencyShiftNumericUpDown.AccessibleName = "频移，赫";
				this.cwShiftNumericUpDown.AccessibleName = "CW 频移，赫";
				this.swapIQCheckBox.AccessibleName = "交换 I 和 Q";
				this.correctIQCheckBox.AccessibleName = "IQ 校正";
				this.snapFrequencyCheckBox.AccessibleName = "对齐网格";
				this.lockCarrierCheckBox.AccessibleName = "锁定载波";
				this.fmStereoCheckBox.AccessibleName = "FM 立体声";
				this.useAntiFadingCheckBox.AccessibleName = "抗衰落";
				// 音频与自动增益
				this.latencyNumericUpDown.AccessibleName = "延迟，毫秒";
				this.unityGainCheckBox.AccessibleName = "单位增益";
				this.filterAudioCheckBox.AccessibleName = "音频滤波";
				this.agcCheckBox.AccessibleName = "启用自动增益";
				this.agcUseHangCheckBox.AccessibleName = "启用保持";
				this.agcSlopeNumericUpDown.AccessibleName = "自动增益斜率，分贝";
				this.agcThresholdNumericUpDown.AccessibleName = "自动增益阈值，分贝";
				this.agcDecayNumericUpDown.AccessibleName = "自动增益衰减，毫秒";
				// 频谱显示
				this.viewComboBox.AccessibleName = "视图";
				this.fftWindowComboBox.AccessibleName = "窗函数";
				this.fftResolutionComboBox.AccessibleName = "FFT 分辨率，单位点";
				this.markPeaksCheckBox.AccessibleName = "标记峰值";
				this.useTimestampsCheckBox.AccessibleName = "时间标记";
				this.gradientButton.AccessibleName = "选择渐变";
				this.spectrumStyleComboBox.AccessibleName = "频谱样式";
				// 图形区：纯显示，键盘没有任何操作（PanView 系控件没有按键处理）。
				// 名称留空 + 角色 None 让它不被朗读，同时退出 Tab 序——否则 Tab 会
				// 停在它上面念不出任何内容，变成两个"静音空白"的停留点。
				this.spectrumAnalyzer.AccessibleName = string.Empty;
				this.spectrumAnalyzer.AccessibleRole = AccessibleRole.None;
				this.spectrumAnalyzer.TabStop = false;
				this.waterfall.AccessibleName = string.Empty;
				this.waterfall.AccessibleRole = AccessibleRole.None;
				this.waterfall.TabStop = false;
				this.spectrumPanel.AccessibleName = string.Empty;
				this.spectrumPanel.AccessibleRole = AccessibleRole.None;
				// 折叠面板的名称与角色由 CollapsiblePanel 自己算（名称带"已展开/已收起"），
				// 这里不要再覆盖，否则会把状态后缀冲掉。
				this.groupBox1.AccessibleName = "频谱";
				this.smoothingGroupBox.AccessibleName = "平滑";
				// 键盘开合折叠面板后播报状态；鼠标点击不经过这里，行为不变。
				this.WireCollapsiblePanel(this.sourceCollapsiblePanel);
				this.WireCollapsiblePanel(this.radioCollapsiblePanel);
				this.WireCollapsiblePanel(this.audioCollapsiblePanel);
				this.WireCollapsiblePanel(this.agcCollapsiblePanel);
				this.WireCollapsiblePanel(this.fftCollapsiblePanel);
				// 图标按钮默认只响应空格，不响应回车（回车只对窗体的默认按钮生效，
				// 本窗体没有设 AcceptButton）。只有图标的按钮按回车毫无反应，
				// 用户会以为按钮坏了，所以这里统一把回车补成"点击"。
				this.WireEnterActivation();
				// 解调模式单选按钮补回车选中：这些按钮原本只认空格，回车毫无反应。
				this.WireModeRadioEnterActivation();
				// 滑块的量程与单位：读屏默认只念裸刻度（"范围 滑块 5"），
				// 无法判断是什么参数、5 代表多少。统一在这里补名称、说明与刻度换算。
				this.ConfigureSliderSpeech();
			}
			catch (Exception ex)
			{
				// 原先是空 catch：命名中途失败只影响名字，但失败原因一个字不留，
				// 事后只能看到「某些控件念不出名字」，查不到是哪一处、什么异常。
				if (this._accessibilityAnnouncer != null)
				{
					this._accessibilityAnnouncer.Diag("A11Y NAMES FAIL " + ex.GetType().Name + ":" + ex.Message);
				}
			}
		}

		/// <summary>
		/// 给 10 个滑块补"这是什么参数"。
		///
		/// 只写可访问名称，不注入换算、不加单位：读屏念"名称 滑块 数字"，例如"音量 滑块 50"。
		/// 不改 Minimum/Maximum/Value/事件，滑块行为与保存的配置值完全不变。
		/// 原始刻度的实际含义仅供维护参考：音量 25..60、对比度 -24..24、
		/// 显示范围 1..15（写进 DisplayRange 时 ×10）、显示偏移（写进 DisplayOffset 时 ×10）。
		/// </summary>
		private void ConfigureSliderSpeech()
		{
			// 朗读统一为"名称 + 当前刻度数字"，不换算、不加单位（人工明确要求）。
			// 例：音量 滑块 50。换算能力仍留在 A11yTrackBar 里，需要时在这里注入即可。
			MainForm.SetSliderSpeech(this.audioGainTrackBar, "音量");
			MainForm.SetSliderSpeech(this.fftSpeedTrackBar, "刷新速度");
			MainForm.SetSliderSpeech(this.sAttackTrackBar, "频谱起音");
			MainForm.SetSliderSpeech(this.sDecayTrackBar, "频谱衰减");
			MainForm.SetSliderSpeech(this.wAttackTrackBar, "瀑布起音");
			MainForm.SetSliderSpeech(this.wDecayTrackBar, "瀑布衰减");
			MainForm.SetSliderSpeech(this.fftZoomTrackBar, "缩放");
			MainForm.SetSliderSpeech(this.fftContrastTrackBar, "对比度");
			MainForm.SetSliderSpeech(this.fftOffsetTrackBar, "显示偏移");
			MainForm.SetSliderSpeech(this.fftRangeTrackBar, "显示范围");
		}

		/// <summary>
		/// 单个滑块的朗读配置。control 为空时静默跳过。
		///
		/// 只写名称、清空说明：读屏念"名称 滑块 数字"就停，再跟一句量程说明会让每次 Tab 都拖得很长。
		/// 不注入换算函数，可访问值就是 TrackBar 原生刻度，不做任何单位变换。
		/// </summary>
		private static void SetSliderSpeech(TrackBar control, string name)
		{
			if (control == null)
			{
				return;
			}
			control.AccessibleName = name;
			control.AccessibleDescription = string.Empty;
		}

		/// <summary>
		/// P3：频谱朗读。F6 进入后，方向键在频谱上移动虚拟光标，
		/// 每次移动朗读"频率 + 强度"；空格把电台调到光标位置；Ctrl+P 念最强峰；Escape 退出。
		///
		/// 刻意不做成 Tab 停留点：频谱是纯绘图控件，进 Tab 序只会多一个念不出内容的停留点；
		/// 也不用 Control.Focus() 抢焦点，所以启动标题朗读、既有 Tab 序全部原样不变。
		/// </summary>
		private void WireSpectrumReader()
		{
			base.KeyDown -= this.MainForm_KeyDown;
			base.KeyDown += this.MainForm_KeyDown;
			// 焦点停在频率框、滑块这类控件上时，方向键会被控件自己在 ProcessCmdKey
			// 或 ProcessDialogKey 阶段吃掉，窗体根本收不到 KeyDown。消息过滤器工作在任何
			// 控件之前，因此补一层，保证频谱区激活时方向键一定由这里处理。
			if (this._spectrumKeyFilter == null)
			{
				this._spectrumKeyFilter = new MainForm.SpectrumKeyFilter(this);
				Application.AddMessageFilter(this._spectrumKeyFilter);
			}
		}

		/// <summary>
		/// 频谱区／瀑布区按键过滤器。
		/// 只在主窗体（或其子控件）持有焦点、且朗读区处于激活状态时接管方向键，
		/// 其余按键一律放行，不影响频率框切位、滑块调值等既有行为。
		/// </summary>
		private sealed class SpectrumKeyFilter : IMessageFilter
		{
			private const int WmKeyDown = 0x0100;

			// F10 走的是系统键消息，不是普通按键消息。裸 F10 在 Windows 里被当成
			// “激活菜单栏”，消息类型是 WM_SYSKEYDOWN；主窗体没有菜单栏，这个键此前
			// 谁也没接，等于按下去毫无反应。只为这一个键放行这条消息，其余系统键不碰。
			private const int WmSysKeyDown = 0x0104;

			private const int WmLeftButtonDown = 0x0201;

			private const int WmRightButtonDown = 0x0204;

			private const int WmMiddleButtonDown = 0x0207;

			private readonly MainForm _owner;

			internal SpectrumKeyFilter(MainForm owner)
			{
				this._owner = owner;
			}

			public bool PreFilterMessage(ref Message m)
			{
				// 鼠标按下说明用户改用鼠标了：退出朗读区，交给被点中的控件自己处理方向键。
				// 不加这条会出现"频谱区激活时点了音量滑块，之后按左右键动的是频谱光标、滑块纹丝不动"。
				// 只退出、不吞消息，点击照常生效。
				if (m.Msg == SpectrumKeyFilter.WmLeftButtonDown || m.Msg == SpectrumKeyFilter.WmRightButtonDown || m.Msg == SpectrumKeyFilter.WmMiddleButtonDown)
				{
					if (Form.ActiveForm == this._owner)
					{
						if (this._owner._spectrumReaderActive)
						{
							this._owner.ExitSpectrumReader();
						}
						if (this._owner._waterfallReaderActive)
						{
							this._owner.ExitWaterfallReader();
						}
						// 三个列表也是软焦点：不退的话，点了滑块之后方向键还在列表里走，
						// 滑块纹丝不动——和上面两个朗读区是同一个问题。
						if (this._owner._signalListActive)
						{
							this._owner.ExitSignalList(false);
						}
						if (this._owner._favoriteListActive)
						{
							this._owner.ExitFavoriteList(false);
						}
						if (this._owner._recordingListActive)
						{
							this._owner.ExitRecordingList(false);
						}
					}
					return false;
				}
				if (m.Msg != SpectrumKeyFilter.WmKeyDown)
				{
					// F10 是以 WM_SYSKEYDOWN 到达的，会被这层“只收 WM_KEYDOWN”挡掉，
					// 结果是按 F10 什么也不发生（兜底 KeyDown 里也没有 F10 分支）。
					// 只放行裸 F10 这一个系统键；Alt 组合、Alt+F4 等仍走系统默认路径。
					bool bareF10SysKey = m.Msg == SpectrumKeyFilter.WmSysKeyDown
						&& ((Keys)(int)m.WParam & Keys.KeyCode) == Keys.F10
						&& Control.ModifierKeys == Keys.None;
					if (!bareF10SysKey)
					{
						return false;
					}
				}
				// 主窗体失活（例如打开了设备设置对话框）时不接管，避免抢子窗口的键。
				if (Form.ActiveForm != this._owner || !this._owner.ContainsFocus)
				{
					return false;
				}
				Keys key = (Keys)(int)m.WParam & Keys.KeyCode;
				bool ctrl = (Control.ModifierKeys & Keys.Control) == Keys.Control;
				bool shift = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;
				bool alt = (Control.ModifierKeys & Keys.Alt) == Keys.Alt;
				// 长按修饰键时系统每 33 毫秒补发一次 KEYDOWN。每补一次就同步写两行日志，
				// UI 线程会被磁盘 I/O 拖住，表现出来就是"快捷键时灵时不灵"。
				bool repeatedKey = (m.LParam.ToInt64() & 0x40000000L) != 0L;
				if (this._owner._accessibilityAnnouncer.DiagEnabled
					&& !(repeatedKey && MainForm.IsModifierKeyForDiag(key)))
				{
					this._owner._accessibilityAnnouncer.Diag("FILTER " + key.ToString() + " ctrl=" + (ctrl ? "1" : "0") + " shift=" + (shift ? "1" : "0") + " alt=" + (alt ? "1" : "0") + " spectrum=" + (this._owner._spectrumReaderActive ? "1" : "0") + " waterfall=" + (this._owner._waterfallReaderActive ? "1" : "0"));
				}
				// 播报历史（M32）：按住 F11 或 F12 时系统每 33 毫秒补发一次 KEYDOWN，
				// 会把游标一口气退到最早并连续念十几条。历史翻页只认首按。
				if (repeatedKey && !ctrl && !shift && !alt
					&& (key == Keys.F11 || key == Keys.F12))
				{
					return true;
				}
				if (this._owner.HandleGlobalNavigationShortcut(key, ctrl, shift, alt))
				{
					return true;
				}
				if (key == Keys.F1 && !ctrl && !shift && !alt)
				{
					this._owner.AnnounceShortcutHelp();
					return true;
				}
				if (key == Keys.F2 && ctrl && !shift && !alt)
				{
					this._owner.AnnounceBandModeStateDetail();
					return true;
				}
				if (key == Keys.F2 && !ctrl && !shift && !alt)
				{
					this._owner.AnnounceStatusSummary();
					return true;
				}
				if (key == Keys.F6 && !ctrl && !shift && !alt)
				{
					this._owner.ToggleSpectrumReader();
					return true;
				}
				if (key == Keys.F7 && !ctrl && !shift && !alt)
				{
					this._owner.ToggleWaterfallReader();
					return true;
				}
				if (key == Keys.F9 && !alt && !shift)
				{
					// 裸 F9 = 巡听当前波段；Ctrl+F9 = 循环巡听（M39）。
					// 原来这里是“扫一遍 / 循环扫”，巡听把它接管了：没信号的段自然不停，
					// 有信号才停下让人听，等于加强版扫描。只想扫不想听，用裸 S 全频段扫。
					// 循环那一路仍在 Ctrl+F9，所以不用记新键，也不用另起修饰组。
					this._owner.ToggleListenTour(ctrl);
					return true;
				}
				if (key == Keys.Escape && (this._owner._scanActive || this._owner._tourListening)
					&& !this._owner._signalListActive && !this._owner._recordingListActive
					&& !this._owner._favoriteListActive
					&& !this._owner._spectrumReaderActive && !this._owner._waterfallReaderActive)
				{
					if (this._owner._tourListening)
					{
						// 试听阶段按 Escape：停在当前这个台，不回到起始频率，
						// 主动按停多半是想接着听它。
						this._owner.StopListenTour(true, false, "esc");
					}
					else
					{
						// 扫描阶段（含巡听的扫描段）按 Escape：扫描自己收，
						// 巡听会话由 StopBandScan 里的 _tourActive 判断一并收掉。
						this._owner.StopBandScan(true, true);
					}
					return true;
				}
				if (key == Keys.F8 && !ctrl && !shift && !alt)
				{
					this._owner.ToggleSignalList();
					return true;
				}
				// F5 统一在这里进：瀑布区那个 F5 是“刷新快照”，必须留给它，
				// 所以排除瀑布激活的情况；其余三个读屏区（频谱、信号列表、收藏列表）
				// 都不把 F5 当自己的键，谁激活都直接切到收藏列表，不用先退出再按。
				if (key == Keys.F5 && !ctrl && !shift && !alt && !this._owner._waterfallReaderActive)
				{
					this._owner.ToggleFavoriteList();
					return true;
				}
				// F10 在四个读屏区里都不承担别的职责，所以不设排除条件：谁激活都直接切到录音列表。
				// 裸 F10 此前完全空闲，普通的 F 键序列里只剩它；窗体没有菜单栏，
				// 也就不存在“F10 激活菜单”那个老问题。
				if (key == Keys.F10 && !ctrl && !shift && !alt)
				{
					this._owner.ToggleRecordingList();
					return true;
				}
				// 录音列表：与收藏列表、信号列表同一层软焦点，同样在四个读屏区之前判断。
				// 按拍板结论不做列表内删除，删除仍走资源管理器，所以这里没有 Delete 分支。
				if (this._owner._recordingListActive)
				{
					bool recordingListHandled = true;
					switch (key)
					{
						case Keys.Up:
							this._owner.MoveRecordingListCursor(-1);
							break;
						case Keys.Down:
							this._owner.MoveRecordingListCursor(1);
							break;
						case Keys.Home:
							this._owner.JumpRecordingListEdge(false);
							break;
						case Keys.End:
							this._owner.JumpRecordingListEdge(true);
							break;
						case Keys.Space:
						case Keys.Enter:
							this._owner.PlayRecordingListCursor();
							break;
						case Keys.Escape:
							this._owner.ExitRecordingList();
							break;
						case Keys.Tab:
							this._owner.ExitRecordingList(false);
							recordingListHandled = false;
							break;
						default:
							recordingListHandled = false;
							break;
					}
					return recordingListHandled;
				}
				// 收藏列表：和信号列表同一层软焦点，要排在两个读屏区之前判断，
				// 因为读屏区激活时方向键归它们，晚一步收藏列表就拿不到上下键了。
				if (this._owner._favoriteListActive)
				{
					bool favoriteListHandled = true;
					switch (key)
					{
						case Keys.Up:
							this._owner.MoveFavoriteListCursor(-1);
							break;
						case Keys.Down:
							this._owner.MoveFavoriteListCursor(1);
							break;
						case Keys.Home:
							this._owner.JumpFavoriteListEdge(false);
							break;
						case Keys.End:
							this._owner.JumpFavoriteListEdge(true);
							break;
						case Keys.Space:
						case Keys.Enter:
							this._owner.TuneToFavoriteListCursor();
							break;
						case Keys.Delete:
							if (ctrl || shift || alt)
							{
								favoriteListHandled = false;
							}
							else
							{
								this._owner.RemoveFavoriteListCursor();
							}
							break;
						// 1.8.59：列表内三个裸键。L 只重排这张表（裸 L 本来也没有用途）；
						// E 导出、I 导入取 Export / Import，带修饰键的一概交回全局处理。
						case Keys.L:
							if (ctrl || shift || alt)
							{
								favoriteListHandled = false;
							}
							else
							{
								this._owner.ToggleFavoriteListSort();
							}
							break;
						case Keys.E:
							if (ctrl || shift || alt)
							{
								favoriteListHandled = false;
							}
							else
							{
								this._owner.ExportFavoriteStationsForKeyboard();
							}
							break;
						case Keys.I:
							if (ctrl || shift || alt)
							{
								favoriteListHandled = false;
							}
							else
							{
								this._owner.ImportFavoriteStationsForKeyboard();
							}
							break;
						case Keys.Escape:
							this._owner.ExitFavoriteList();
							break;
						case Keys.Tab:
							this._owner.ExitFavoriteList(false);
							favoriteListHandled = false;
							break;
						default:
							favoriteListHandled = false;
							break;
					}
					return favoriteListHandled;
				}
				if (this._owner._signalListActive)
				{
					bool signalListHandled = true;
					switch (key)
					{
						case Keys.Up:
							this._owner.MoveSignalListCursor(-1);
							break;
						case Keys.Down:
							this._owner.MoveSignalListCursor(1);
							break;
						case Keys.Home:
							this._owner.JumpSignalListEdge(false);
							break;
						case Keys.End:
							this._owner.JumpSignalListEdge(true);
							break;
						case Keys.Space:
						case Keys.Enter:
							this._owner.TuneToSignalListCursor();
							break;
						case Keys.R:
							if (ctrl || shift || alt)
							{
								signalListHandled = false;
							}
							else
							{
								this._owner.RefreshSignalListByKey();
							}
							break;
						// A 取 Add：把列表里的信号一次全部加入收藏（1.8.60）；带修饰键交回全局（Ctrl+Shift+A 是 AM）。
						case Keys.A:
							if (ctrl || shift || alt)
							{
								signalListHandled = false;
							}
							else
							{
								this._owner.AddSignalListToFavoritesForKeyboard();
							}
							break;
						// L 只在列表里改排序，不动全局的解调模式（裸 L 是 LSB）。
						case Keys.L:
							if (ctrl || shift || alt)
							{
								signalListHandled = false;
							}
							else
							{
								this._owner.ToggleSignalListSort();
							}
							break;
						case Keys.P:
							if (ctrl && !shift && !alt)
							{
								this._owner.AnnounceSignalListCursor(0);
							}
							else
							{
								signalListHandled = false;
							}
							break;
						case Keys.Escape:
							this._owner.ExitSignalList();
							break;
						case Keys.Tab:
							// 用户要切走，顺手退出，但不吞掉 Tab。
							this._owner.ExitSignalList(false);
							signalListHandled = false;
							break;
						default:
							signalListHandled = false;
							break;
					}
					return signalListHandled;
				}
				if (this._owner._waterfallReaderActive)
				{
					// 两份各写一遍时已经分叉过：频谱区的 P 键，这里判了三个修饰键，
					// 兜底 KeyDown 只判 Ctrl。合成一份之后不存在两套口径。
					return this._owner.HandleWaterfallReaderKey(key, ctrl, shift, alt);
				}
				if (!this._owner._spectrumReaderActive)
				{
					return false;
				}
				return this._owner.HandleSpectrumReaderKey(key, ctrl, shift, alt);
			}
		}

		/// <summary>
		/// 瀑布朗读区按一个键。消息过滤器与兜底 KeyDown 共用这一份：
		/// 分两份写过一次，频谱区的 P 键就已经分叉（一边只判 Ctrl，一边判了三个修饰键）。
		/// </summary>
		private bool HandleWaterfallReaderKey(Keys key, bool ctrl, bool shift, bool alt)
		{
			bool handled = true;
			switch (key)
			{
				case Keys.F5:
					if (ctrl || shift || alt)
					{
						handled = false;
					}
					else
					{
						this.RefreshWaterfallSnapshot();
					}
					break;
				case Keys.Left:
					this.MoveWaterfallCursor(-1);
					break;
				case Keys.Right:
					this.MoveWaterfallCursor(1);
					break;
				case Keys.Up:
					this.MoveWaterfallFrame(-1);
					break;
				case Keys.Down:
					this.MoveWaterfallFrame(1);
					break;
				case Keys.Home:
					this.JumpWaterfallEdge(false);
					break;
				case Keys.End:
					this.JumpWaterfallEdge(true);
					break;
				case Keys.Space:
					this.TuneToWaterfallCursor();
					break;
				case Keys.Tab:
					// 用户要切走，顺手退出瀑布区，但不吞掉 Tab。
					this.ExitWaterfallReader();
					handled = false;
					break;
				case Keys.Escape:
					this.ExitWaterfallReader();
					break;
				default:
					handled = false;
					break;
			}
			return handled;
		}

		/// <summary>频谱朗读区按一个键，与瀑布那一份同一个理由。</summary>
		/// <remarks>P 键要求 Ctrl 且无 Shift／Alt：Ctrl+Shift+P 之类不能落到「念最强峰」上。</remarks>
		private bool HandleSpectrumReaderKey(Keys key, bool ctrl, bool shift, bool alt)
		{
			bool handled = true;
			switch (key)
			{
				case Keys.Left:
					this.MoveSpectrumCursor(-1);
					break;
				case Keys.Right:
					this.MoveSpectrumCursor(1);
					break;
				case Keys.Home:
					this.JumpSpectrumEdge(false);
					break;
				case Keys.End:
					this.JumpSpectrumEdge(true);
					break;
				case Keys.Space:
					this.TuneToSpectrumCursor();
					break;
				case Keys.Escape:
					this.ExitSpectrumReader();
					break;
				case Keys.P:
					if (ctrl && !shift && !alt)
					{
						this.AnnounceStrongestPeak();
					}
					else
					{
						handled = false;
					}
					break;
				case Keys.Tab:
					// 用户要切到别的控件，顺手退出频谱区，避免方向键一直被拦住。
					this.ExitSpectrumReader();
					handled = false;
					break;
				default:
					handled = false;
					break;
			}
			return handled;
		}

		/// <summary>
		/// 纯修饰键。它们的按下与重复在 FILTER 行里已有记录，KEY 行再记一遍只是噪音；
		/// 长按时每个重复事件都要同步写盘，反而会拖慢按键响应。
		/// </summary>
		private static bool IsModifierKeyForDiag(Keys key)
		{
			return key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu
				|| key == Keys.LControlKey || key == Keys.RControlKey
				|| key == Keys.LShiftKey || key == Keys.RShiftKey
				|| key == Keys.LMenu || key == Keys.RMenu;
		}

		private void MainForm_KeyDown(object sender, KeyEventArgs e)
		{
			// 诊断开关打开时记录按键，便于日后排查"某键没反应"这类问题。
			if (this._accessibilityAnnouncer.DiagEnabled && !MainForm.IsModifierKeyForDiag(e.KeyCode))
			{
				this._accessibilityAnnouncer.Diag("KEY " + e.KeyCode.ToString() + " ctrl=" + (e.Control ? "1" : "0") + " shift=" + (e.Shift ? "1" : "0") + " alt=" + (e.Alt ? "1" : "0") + " spectrum=" + (this._spectrumReaderActive ? "1" : "0") + " waterfall=" + (this._waterfallReaderActive ? "1" : "0"));
			}
			if (this.HandleGlobalNavigationShortcut(e.KeyCode, e.Control, e.Shift, e.Alt))
			{
				e.Handled = true;
				e.SuppressKeyPress = true;
				return;
			}
			if (e.KeyCode == Keys.F6 && !e.Control && !e.Shift && !e.Alt)
			{
				this.ToggleSpectrumReader();
				e.Handled = true;
				e.SuppressKeyPress = true;
				return;
			}
			if (e.KeyCode == Keys.F7 && !e.Control && !e.Shift && !e.Alt)
			{
				this.ToggleWaterfallReader();
				e.Handled = true;
				e.SuppressKeyPress = true;
				return;
			}
			if (this._waterfallReaderActive)
			{
				if (this.HandleWaterfallReaderKey(e.KeyCode, e.Control, e.Shift, e.Alt))
				{
					e.Handled = true;
					e.SuppressKeyPress = true;
				}
				return;
			}
			if (!this._spectrumReaderActive)
			{
				return;
			}
			if (this.HandleSpectrumReaderKey(e.KeyCode, e.Control, e.Shift, e.Alt))
			{
				e.Handled = true;
				e.SuppressKeyPress = true;
			}
		}

		/// <summary>
		/// 操作提示只念一次。key 相同的提示在本次运行内只返回一次文本，其余返回 null。
		/// 用法固定：拼在状态播报后面（<c>text += OnceHint(...)</c>），不要单独播报。
		/// F1 属于用户主动求帮助，不走这里，每次按都照念。
		/// </summary>
		private string OnceHint(string key, string hint)
		{
			if (!this._spokenHints.Add(key))
			{
				return null;
			}
			return hint;
		}

		/// <summary>
		/// 全局频率、步进和音量快捷键。方向键 Ctrl+Shift 调谐、Shift 精调，F3/F4 只在无修饰键时生效。
		/// Alt 组合一律不拦，Alt+F4 照旧关窗。
		/// </summary>
		private bool HandleGlobalNavigationShortcut(Keys key, bool ctrl, bool shift, bool alt)
		{
			// 一键清空数据（M38）：菜单与二次确认要排在所有分组判定之前。
			// 晚一步的话，菜单打开时按 Ctrl 加数字会直接落到下面的 return false，
			// 菜单就关不掉；在列表或读屏区里按数字也会先被它们吃掉。
			// 这里只吃数字与 Escape，其余键会关掉菜单并把按键照常往下传。
			// 长按补发的 KEYDOWN 由 StartDataCleanupMenu 里的时间窗自行挡掉：
			// repeatedKey 是 SpectrumKeyFilter 的局部变量，这个函数看不见，也拿不到。
			if (this.HandleCleanupMenuKey(key, ctrl, shift))
			{
				return true;
			}
			// 巡听（M39）：空格跳到下一个、左方向键回上一个，只在试听阶段生效。
			// 排在列表与读屏区之前，否则空格会先被调到此处吃掉；
			// 带修饰键的一律不碰，由 HandleTourKey 自己判。
			if (this.HandleTourKey(key, ctrl, shift, alt))
			{
				return true;
			}
			// 快捷键三组：无修饰键、Shift（精调）、Ctrl+Shift（粗调）。
			// 精调用单 Shift 而不是 Ctrl+Alt：Ctrl 或 Alt 只要有一个先到、另一个晚到，组合就散了；
			// 更要命的是 Ctrl+Alt+F4 在 Windows 眼里就是 Alt+F4，用户想精调静噪却把程序关掉。
			// 单 Shift 没有这两种陷阱，而且少按一个键。
			// 其他组合不进入任何一组，避免 Alt+F3 或 Ctrl+F3 被误解释成音量/静噪操作。
			bool plainGroup = !ctrl && !shift && !alt;
			bool coarseGroup = ctrl && shift && !alt;
			bool fineGroup = shift && !ctrl && !alt;
			// 单 Ctrl 只有录音一个用途。单独列一组，是为了让 Ctrl+R 在信号列表里
			// 也能用（列表把带修饰键的 R 交回这里），同时不把其他 Ctrl 组合放进来。
			bool ctrlGroup = ctrl && !shift && !alt;
			if (!plainGroup && !coarseGroup && !fineGroup && !ctrlGroup)
			{
				return false;
			}
			if (ctrlGroup)
			{
				switch (key)
				{
					// 录音：Ctrl 加 R 取 Record，单手按得到；裸 R 已经给了"切 RAW 解调"，不能复用。
					case Keys.R:
						this.ToggleRecordingForKeyboard();
						return true;
				}
				return false;
			}
			if (coarseGroup)
			{
				switch (key)
				{
					case Keys.Up:
						this.AdjustTunedFrequency(1, false);
						return true;
					case Keys.Down:
						this.AdjustTunedFrequency(-1, false);
						return true;
					case Keys.Left:
						this.AdjustFrequencyStep(-1);
						return true;
					case Keys.Right:
						this.AdjustFrequencyStep(1);
						return true;
					case Keys.PageUp:
						this.AdjustFrontendGain(1);
						return true;
					case Keys.PageDown:
						this.AdjustFrontendGain(-1);
						return true;
					case Keys.Home:
						this.AdjustBandwidthForKeyboard(1, false);
						return true;
					case Keys.End:
						this.AdjustBandwidthForKeyboard(-1, false);
						return true;
					// 音调用加号减号：语义即加与减，不必记字母；小键盘的加号减号一并认。
					case Keys.Oemplus:
					case Keys.Add:
						this.AdjustCwToneForKeyboard(1);
						return true;
					case Keys.OemMinus:
					case Keys.Subtract:
						this.AdjustCwToneForKeyboard(-1);
						return true;
					// 打开录音目录放在 Shift 精调组里，见下面的 R 分支。
					case Keys.Q:
						this.ToggleSquelchForKeyboard();
						return true;
					case Keys.F3:
						this.AdjustSquelchForKeyboard(1, MainForm.SquelchCoarseStep);
						return true;
					case Keys.F4:
						this.AdjustSquelchForKeyboard(-1, MainForm.SquelchCoarseStep);
						return true;
					case Keys.F5:
						this.ToggleAgcForKeyboard();
						return true;
					// 开始/停止接收原本只能 Tab 到按钮再按空格，盲人得数着 Tab 找过去。
					// 用 Ctrl 加 Shift 加空格，与"开始或停止"这个语义直接对应。
					case Keys.Space:
						this.ToggleRadioForKeyboard();
						return true;
					// 完整键位清单：三千八百字、念五分半。日常用裸 F1（只念当前位置），
					// 这个组合是兜底，帮助文本里不要再把它写成主要入口。
					case Keys.F1:
						this.AnnounceFullShortcutHelp();
						return true;
					// AGC 参数：阈值 F6/F7、衰减 F8/F9、斜率 F11/F12。
					// 跳过 F10 是有意的：F10 是系统级“激活菜单”键，可能被 WinForms 提前吃掉。
					case Keys.F6:
						this.AdjustAgcThresholdForKeyboard(1, false);
						return true;
					case Keys.F7:
						this.AdjustAgcThresholdForKeyboard(-1, false);
						return true;
					case Keys.F8:
						this.AdjustAgcDecayForKeyboard(1, false);
						return true;
					case Keys.F9:
						this.AdjustAgcDecayForKeyboard(-1, false);
						return true;
					case Keys.F11:
						this.AdjustAgcSlopeForKeyboard(1, false);
						return true;
					case Keys.F12:
						this.AdjustAgcSlopeForKeyboard(-1, false);
						return true;
					// 滤波器阶数：T 在左取增、Y 在右取减，和频率、带宽的方向约定一致。
					// 量程 10 到 9999，粗调一次一百阶，精调一次十阶（见 Shift 组）。
					case Keys.T:
						this.AdjustFilterOrderForKeyboard(1, false);
						return true;
					case Keys.Y:
						this.AdjustFilterOrderForKeyboard(-1, false);
						return true;
					// 解调细节五个开关，原来只能 Tab 到复选框按空格。键位全部核过是空的：
					// M 静音、O 立体声、B 窗类型、H 同步检波、Z 抗衰落。
					case Keys.M:
						this.ToggleMuteForKeyboard();
						return true;
					case Keys.O:
						this.ToggleFmStereoForKeyboard();
						return true;
					case Keys.B:
						this.CycleFilterTypeForKeyboard();
						return true;
					case Keys.H:
						this.ToggleLockCarrierForKeyboard();
						return true;
					case Keys.Z:
						this.ToggleAntiFadingForKeyboard();
						return true;
					// 频率校正（PPM）：P 增大、V 减小、F 只念当前值、0 归零。
					// 调的是"发给硬件的那个数"，属于粗调；一 ppm 的精调落在 Shift 组。
					// 四个键在全部 switch 块里此前零占用（P/V/F/D0 全仓无裸用）。
					case Keys.P:
						this.AdjustPpmCorrectionForKeyboard(1, false);
						return true;
					case Keys.V:
						this.AdjustPpmCorrectionForKeyboard(-1, false);
						return true;
					case Keys.F:
						this.AnnouncePpmCorrection();
						return true;
					case Keys.D0:
					case Keys.NumPad0:
						this.ResetPpmCorrectionForKeyboard();
						return true;
					// 收听日志摘要（M35）：3 与日志、录音一类"事后回看"的东西归在一起。
					case Keys.D3:
					case Keys.NumPad3:
						this.AnnounceListenLogSummary();
						return true;
					// 一键清空数据（M38）：9 是这一族里唯一还空着的数字键。
					// 它不直接删，先念清单，再按同一个数字确认，具体在 MainForm.A11yCleanup 里。
					case Keys.D9:
					case Keys.NumPad9:
						this.StartDataCleanupMenu();
						return true;
					// 状态播报详略（1.8.59）：1 取"一档"，在详版和简版之间切换，写回配置。
					case Keys.D1:
					case Keys.NumPad1:
						this.ToggleStatusDetailForKeyboard();
						return true;
					// 扫描门限（1.8.59）：7 减一更灵敏、8 加一更严格，立刻生效并写回配置。
					case Keys.D7:
					case Keys.NumPad7:
						this.AdjustScanThresholdForKeyboard(-1);
						return true;
					case Keys.D8:
					case Keys.NumPad8:
						this.AdjustScanThresholdForKeyboard(1);
						return true;
					// 上次扫描结果（1.8.63）：6 是 Ctrl+Shift 数字组里还空着的键，紧挨 7/8 门限。
					case Keys.D6:
					case Keys.NumPad6:
						this.OpenLastScanResultsForKeyboard();
						return true;
					case Keys.A:
						this.SwitchDemodulatorByKeyboard(this.amRadioButton);
						return true;
					case Keys.N:
						this.SwitchDemodulatorByKeyboard(this.nfmRadioButton);
						return true;
					case Keys.W:
						this.SwitchDemodulatorByKeyboard(this.wfmRadioButton);
						return true;
					case Keys.L:
						this.SwitchDemodulatorByKeyboard(this.lsbRadioButton);
						return true;
					case Keys.U:
						this.SwitchDemodulatorByKeyboard(this.usbRadioButton);
						return true;
					case Keys.D:
						this.SwitchDemodulatorByKeyboard(this.dsbRadioButton);
						return true;
					case Keys.C:
						this.SwitchDemodulatorByKeyboard(this.cwRadioButton);
						return true;
					case Keys.R:
						this.SwitchDemodulatorByKeyboard(this.rawRadioButton);
						return true;
					// 频率直达输入：直接敲目标频率，不再一步步按步进跳。
					case Keys.G:
						this.ShowFrequencyInputDialog();
						return true;
					// I 取 Indicator：轻量的强度监视，不像 F2 那样念一大串。
					case Keys.I:
						this.ToggleSignalMeterForKeyboard();
						return true;
					case Keys.J:
						this.JumpBandPreset(-1);
						return true;
					case Keys.K:
						this.JumpBandPreset(1);
						return true;
					case Keys.OemQuestion:
					case Keys.Divide:
						this.CycleWideNarrowMode();
						return true;
					case Keys.S:
						this.AddFavoriteStationForKeyboard();
						return true;
					// E 取 Export：把信号列表原样落到 TestLogs，扫描结果不因退出而丢。
					case Keys.E:
						this.ExportSignalListForKeyboard();
						return true;
					// 守听警戒（M34）：一个键循环三态。X 是这一组里最后一个空字母。
					case Keys.X:
						this.CycleWatchMode();
						return true;
					case Keys.Delete:
						this.RemoveFavoriteStationForKeyboard();
						return true;
					case Keys.Oemcomma:
						this.JumpFavoriteStationForKeyboard(-1);
						return true;
					case Keys.OemPeriod:
						this.JumpFavoriteStationForKeyboard(1);
						return true;
				}
			}
			// Shift 精调：粗调负责快速跨越，精调负责临门一脚。
			// 静噪精调落在 F3/F4，和粗调 Ctrl+Shift+F3/F4 同一组键，只差一个 Ctrl，不必记两对键。
			// 代价是 F3/F4 无修饰是音量，手压在 Shift 上按会调成静噪——播报立刻念出静噪阈值，听得出。
			// F1/F2 不再参与静噪，保持空闲：F2 是状态播报，Shift 加 F2 与它只差一个修饰键，
			// 放在同一对键上最容易误触；Shift 加 F1 同理让出来，以后留给别的用途。
			// 频率与带宽也进这一组：频率步进细分成十分之一，带宽从百分之十降到百分之一。
			// 前放增益不进这一组：设备增益是离散档位，TryAdjustGain 只能按档走，没有更细的台阶。
			if (fineGroup)
			{
				// 三个列表打开时方向键都归列表导航：在列表里按 Shift 加方向键，意图几乎一定是走动。
				// 原来只判信号列表，录音列表和收藏列表里按 Shift 加方向键会去调频率——
				// 想翻下一条却把台调走了。三者行为一致，才是可预期的。
				if ((this._signalListActive || this._recordingListActive || this._favoriteListActive)
					&& (key == Keys.Up || key == Keys.Down || key == Keys.Home || key == Keys.End))
				{
					return false;
				}
				switch (key)
				{
					case Keys.F3:
						this.AdjustSquelchForKeyboard(1, MainForm.SquelchFineStep);
						return true;
					case Keys.F4:
						this.AdjustSquelchForKeyboard(-1, MainForm.SquelchFineStep);
						return true;
					case Keys.Up:
						this.AdjustTunedFrequency(1, true);
						return true;
					case Keys.Down:
						this.AdjustTunedFrequency(-1, true);
						return true;
					case Keys.Home:
						this.AdjustBandwidthForKeyboard(1, true);
						return true;
					case Keys.End:
						this.AdjustBandwidthForKeyboard(-1, true);
						return true;
					case Keys.F6:
						this.AdjustAgcThresholdForKeyboard(1, true);
						return true;
					case Keys.F7:
						this.AdjustAgcThresholdForKeyboard(-1, true);
						return true;
					case Keys.F8:
						this.AdjustAgcDecayForKeyboard(1, true);
						return true;
					case Keys.F9:
						this.AdjustAgcDecayForKeyboard(-1, true);
						return true;
					case Keys.F11:
						this.AdjustAgcSlopeForKeyboard(1, true);
						return true;
					case Keys.F12:
						this.AdjustAgcSlopeForKeyboard(-1, true);
						return true;
					// 频率校正精调：一 ppm 一档，够把残余误差压到几十赫兹。
					case Keys.P:
						this.AdjustPpmCorrectionForKeyboard(1, true);
						return true;
					case Keys.V:
						this.AdjustPpmCorrectionForKeyboard(-1, true);
						return true;
					// 1.8.61：Shift 加 0 归零与粗调组 Ctrl 加 Shift 加 0 重复，已收敛，只保留粗调组一处。
					// 打开录音目录：取 R，和 Ctrl 加 R 录音同一个字母，一个管录、一个管找。
					// 这里没有 r 的其他用途，Ctrl 加 Shift 加 R 则留给切 RAW 解调。
					case Keys.R:
						this.OpenRecordingFolderForKeyboard();
						return true;
					case Keys.T:
						this.AdjustFilterOrderForKeyboard(1, true);
						return true;
					case Keys.Y:
						this.AdjustFilterOrderForKeyboard(-1, true);
						return true;
					// 设置快照：E 取 Export，和 Ctrl+Shift+E 导出信号列表同一个字母，一个存列表、一个存参数。
					case Keys.E:
						this.ExportSettingsForKeyboard();
						return true;
				}
				return false;
			}
			if (plainGroup)
			{
				// 停止播报（M32）：Esc 只在没有任何上下文时承担这一件事。
				// 三个列表、频谱与瀑布读屏区、扫描与巡听进行中一律交回去，
				// 退出列表、退出读屏区、停止扫描的行为一个字都不改。
				// 巡听（M39）必须在这里就让开：停止巡听的分支写在 SpectrumKeyFilter 里，
				// 排在 HandleGlobalNavigationShortcut 之后，被这儿吃掉就永远轮不到它。
				// 1.8.8 首测按 Escape 没停巡听，就是被这儿当成“停止播报”吞了。
				if (key == Keys.Escape && !this._scanActive && !this._tourListening
					&& !this._signalListActive && !this._recordingListActive
					&& !this._favoriteListActive
					&& !this._spectrumReaderActive && !this._waterfallReaderActive)
				{
					this._accessibilityAnnouncer.StopSpeaking();
					return true;
				}
				// 播报历史（M32）：F11 往旧、F12 往新。裸 F11/F12 此前无人接。
				// 列表与读屏区都不使用这两个键，所以不设豁免，任何位置都能重听。
				if (key == Keys.F11)
				{
					this._accessibilityAnnouncer.ReplaySpeechHistory(-1);
					return true;
				}
				if (key == Keys.F12)
				{
					this._accessibilityAnnouncer.ReplaySpeechHistory(1);
					return true;
				}
				// 台名与备注（M33）：裸 N 取 Name。带修饰键的 N 属于 Ctrl+Shift 组（NFM），
				// 刚按过 Ctrl+Shift+S 的人若没松手，按下去切的是解调模式，所以收藏成功的
				// 播报里专门写了「松掉 Ctrl 和 Shift」。
				if (key == Keys.N)
				{
					this.NameFavoriteStationForKeyboard();
					return true;
				}
				// 全频段扫描（M37）：裸 S 取 Sweep。裸键组此前只用掉 Esc、F11、F12、N、F3、F4，
				// S 是空的；带修饰键的 S 是收藏（Ctrl 加 Shift 加 S），两者不冲突。
				if (key == Keys.S)
				{
					this.StartFullBandSweep();
					return true;
				}
				if (key == Keys.F3)
				{
					this.AdjustVolumeForKeyboard(1);
					return true;
				}
				if (key == Keys.F4)
				{
					this.AdjustVolumeForKeyboard(-1);
					return true;
				}
			}
			return false;
		}

		private void SwitchDemodulatorByKeyboard(RadioButton radioButton)
		{
			if (radioButton == null)
			{
				this._accessibilityAnnouncer.Announce("解调模式不可用", false);
				return;
			}
			long frequencyBefore = this.Frequency;
			DetectorType target = this.GetModeForRadioButton(radioButton);
			// 快捷键切模式时，若当前波段的原生模式不是它，就一并跳到这个模式的归属波段。
			// 否则会念出"已切换到 WFM 宽带调频，中波广播，526点5 千赫"这种自相矛盾的组合：
			// 526.5 千赫是中波广播，那里不该用 WFM，WFM 的归属是调频广播 87 兆赫。
			int homeBandIndex = this.FindHomeBandForMode(target);
			int previousBandIndex = this._activeBandIndex;
			bool relocated = homeBandIndex >= 0 && homeBandIndex != previousBandIndex;
			if (relocated)
			{
				// 先把离开波段的参数存回它自己，再改归属，最后让它把频率拉进自己的范围。
				this.SaveCurrentBandState();
				this.SnapshotCurrentBandFrontendState();
				this._activeBandIndex = homeBandIndex;
				this.SetFrequency(this.Frequency, false);
				// 借用波段跳转的同一套机制：让下游一律读写目标波段的格子，
				// 而不是先写进旧波段、事后再搬一遍。
				this._bandStateApplicationIndex = homeBandIndex;
				this._bandStateApplicationState = this.GetBandModeState(homeBandIndex, target);
			}
			bool changed = this._vfo.DetectorType != target || !radioButton.Checked || relocated;
			this._deferModeAnnounceChanged = changed;
			this._deferModeAnnounce = true;
			if (radioButton.Checked && this._vfo.DetectorType != target)
			{
				radioButton.Checked = false;
			}
			if (!radioButton.Checked)
			{
				radioButton.Checked = true;
			}
			if (!radioButton.Checked || this._vfo.DetectorType != target)
			{
				this._deferModeAnnounce = false;
				if (relocated)
				{
					this._bandStateApplicationIndex = -1;
					this._bandStateApplicationState = null;
					this._activeBandIndex = previousBandIndex;
				}
				this._accessibilityAnnouncer.Announce("解调模式切换失败", false);
				return;
			}
			if (relocated)
			{
				// 切换已经完成，移植用的临时快照立刻撤掉，避免影响后续任何一次读写。
				this._bandStateApplicationIndex = -1;
				this._bandStateApplicationState = null;
				this.RestoreBandVolumeForActiveBand();
				this.RestoreBandFrontendStateForActiveBand();
			}
			if (this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				MainForm.BandPreset activeBand = MainForm._bandPresets[this._activeBandIndex];
				if (frequencyBefore >= activeBand.MinimumFrequency
					&& frequencyBefore <= activeBand.MaximumFrequency
					&& this.Frequency != frequencyBefore)
				{
					// 恢复模式的步进和吸附设置时不得顺带改掉用户正在收听的频率。
					this.SetFrequency(frequencyBefore, false);
				}
			}
			string text = this.BuildModeSwitchText(changed);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("MODE SWITCH target=" + target + " checked=" + (radioButton.Checked ? "1" : "0")
					+ " actual=" + this._vfo.DetectorType
					+ " frequencyBefore=" + frequencyBefore
					+ " frequencyAfter=" + this.Frequency
					+ " band=" + this._activeBandIndex
					+ " bandBefore=" + previousBandIndex
					+ " homeBand=" + homeBandIndex
					+ " bandwidth=" + this.FilterBandwidth
					+ " center=" + this._centerFrequency
					+ " vfoFreq=" + this._vfo.Frequency
					+ " ifOffset=" + this._vfo.IFOffset
					+ " filterOffset=" + this.waterfall.FilterOffset
					+ " text=" + text);
			}
			// 播报推迟到带宽压实之后：压实若真改了值，抢在前面念就会和实际不符。
			// 同步链没排上压实（无窗口句柄等）时，这里立刻补一次，保证不漏播。
			if (this._deferModeAnnounce)
			{
				this._deferModeAnnounce = false;
				this._accessibilityAnnouncer.Announce(text, false);
			}
		}

		/// <summary>
		/// 如果当前频率落在某个波段内，即使还没有通过 J/K 建立活动波段，
		/// 也先建立波段约束，保证模式快捷键切换时模式、频率和带宽使用同一套范围。
		/// </summary>
		private bool ActivateBandForCurrentFrequency()
		{
			if (this._vfo == null)
			{
				return false;
			}
			long frequency = this.Frequency;
			if (this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				MainForm.BandPreset active = MainForm._bandPresets[this._activeBandIndex];
				if (frequency >= active.MinimumFrequency && frequency <= active.MaximumFrequency)
				{
					return false;
				}
			}
			int index = this.FindBandIndexForFrequency(frequency);
			if (index >= 0)
			{
				// 频率跨过波段边界：先把离开的波段自己的参数存回它自己的格子，再改归属。
				// 否则这些参数会悬空，下一次按模式键被当成新波段的参数写进去。
				this.SaveCurrentBandState();
				this.SnapshotCurrentBandFrontendState();
				this._activeBandIndex = index;
				this.RestoreBandVolumeForActiveBand();
				this.RestoreBandFrontendStateForActiveBand();
				return true;
			}
			return false;
		}

		private DetectorType GetModeForRadioButton(RadioButton radioButton)
		{
			if (radioButton == this.wfmRadioButton) return DetectorType.WFM;
			if (radioButton == this.nfmRadioButton) return DetectorType.NFM;
			if (radioButton == this.amRadioButton) return DetectorType.AM;
			if (radioButton == this.lsbRadioButton) return DetectorType.LSB;
			if (radioButton == this.usbRadioButton) return DetectorType.USB;
			if (radioButton == this.dsbRadioButton) return DetectorType.DSB;
			if (radioButton == this.cwRadioButton) return DetectorType.CW;
			return DetectorType.RAW;
		}

		/// <summary>
		/// Ctrl+Shift+/：在 WFM 宽带调频和 NFM 窄带调频之间循环。
		/// 仅当当前模式已经是 WFM 或 NFM 时生效，其他模式不切换。
		/// </summary>
		private void CycleWideNarrowMode()
		{
			if (this._vfo == null)
			{
				return;
			}
			DetectorType current = this._vfo.DetectorType;
			if (current != DetectorType.WFM && current != DetectorType.NFM)
			{
				this._accessibilityAnnouncer.Announce("宽窄带切换仅在 WFM 或 NFM 下有效", false);
				return;
			}
			RadioButton target = (current == DetectorType.WFM) ? this.nfmRadioButton : this.wfmRadioButton;
			this.SwitchDemodulatorByKeyboard(target);
		}

		/// <summary>
		/// Ctrl+Shift+J/K：在隐藏波段表之间循环。进入波段时使用范围下限作为开始频率，
		/// 并恢复该波段自己保存的解调模式和完整参数，不与其他波段共享。
		/// </summary>
		private void JumpBandPreset(int direction)
		{
			if (MainForm._bandPresets.Length == 0 || this._vfo == null)
			{
				return;
			}
			long currentFrequency = this.Frequency;
			int index = this._activeBandIndex;
			if (index < 0)
			{
				index = this.FindBandIndexForFrequency(currentFrequency);
			}
			if (index < 0)
			{
				if (direction > 0)
				{
					for (int i = 0; i < MainForm._bandPresets.Length; i++)
					{
						if (MainForm._bandPresets[i].MinimumFrequency > currentFrequency)
						{
							index = i;
							break;
						}
					}
					if (index < 0)
					{
						index = 0;
					}
				}
				else
				{
					for (int i = MainForm._bandPresets.Length - 1; i >= 0; i--)
					{
						if (MainForm._bandPresets[i].MaximumFrequency < currentFrequency)
						{
							index = i;
							break;
						}
					}
					if (index < 0)
					{
						index = MainForm._bandPresets.Length - 1;
					}
				}
			}
			else
			{
				index = (index + direction + MainForm._bandPresets.Length) % MainForm._bandPresets.Length;
			}
			this.ApplyBandPreset(index);
		}

		private int FindBandIndexForFrequency(long frequency)
		{
			for (int i = 0; i < MainForm._bandPresets.Length; i++)
			{
				MainForm.BandPreset band = MainForm._bandPresets[i];
				if (frequency >= band.MinimumFrequency && frequency <= band.MaximumFrequency)
				{
					return i;
				}
			}
			return -1;
		}

		/// <summary>
		/// 某个解调模式“属于”哪个波段。判据只有一条：波段表里这个波段的原生模式就是它。
		/// 当前波段已经是这个模式时原地不动；否则取距离当前频率最近的那个归属波段，
		/// 频率本来就在该波段范围内时距离为 0，因此不会白跳。没有任何波段用这个模式
		/// （例如 DSB、RAW）时返回 -1，表示留在原地。
		/// </summary>
		private int FindHomeBandForMode(DetectorType mode)
		{
			if (this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length
				&& MainForm._bandPresets[this._activeBandIndex].Mode == mode)
			{
				return this._activeBandIndex;
			}
			long frequency = this.Frequency;
			int best = -1;
			long bestDistance = long.MaxValue;
			for (int i = 0; i < MainForm._bandPresets.Length; i++)
			{
				MainForm.BandPreset band = MainForm._bandPresets[i];
				if (band.Mode != mode)
				{
					continue;
				}
				long distance;
				if (frequency < band.MinimumFrequency)
				{
					distance = band.MinimumFrequency - frequency;
				}
				else if (frequency > band.MaximumFrequency)
				{
					distance = frequency - band.MaximumFrequency;
				}
				else
				{
					distance = 0L;
				}
				if (distance < bestDistance)
				{
					bestDistance = distance;
					best = i;
				}
			}
			return best;
		}

		private MainForm.BandRuntimeState GetOrCreateBandRuntimeState(int index)
		{
			MainForm.BandRuntimeState state;
			if (!this._bandRuntimeStates.TryGetValue(index, out state) || state == null)
			{
				state = new MainForm.BandRuntimeState(MainForm._bandPresets[index].Mode);
				this._bandRuntimeStates[index] = state;
			}
			return state;
		}

		private static int[] GetDefaultModeStateRaw(DetectorType mode)
		{
			switch (mode)
			{
			case DetectorType.WFM:
				return (int[])MainForm._defaultWFMState.Clone();
			case DetectorType.NFM:
				return (int[])MainForm._defaultNFMState.Clone();
			case DetectorType.AM:
				return (int[])MainForm._defaultAMState.Clone();
			case DetectorType.LSB:
			case DetectorType.USB:
				return (int[])MainForm._defaultSSBState.Clone();
			case DetectorType.DSB:
				return (int[])MainForm._defaultDSBState.Clone();
			case DetectorType.CW:
				return (int[])MainForm._defaultCWState.Clone();
			default:
				return (int[])MainForm._defaultRAWState.Clone();
			}
		}

		/// <summary>
		/// 一个波段第一次使用某个模式时的种子，必须是纯确定性的：同样的波段、同样的模式，
		/// 任何时候算出来都一样。12 项取模式出厂默认；12–17 项旧配置里没有按模式的默认值，
		/// 这里给固定出厂值，绝不再从运行期配置里取——否则新波段的初始值会跟着别的波段
		/// 刚刚拨动的开关走，那还是串台。
		/// </summary>
		private static int[] GetDefaultModeStateSeed(DetectorType mode)
		{
			int[] raw = MainForm.GetDefaultModeStateRaw(mode);
			int[] seed = new int[MainForm.FavoriteStateLength];
			Array.Copy(raw, seed, Math.Min(raw.Length, seed.Length));
			seed[12] = 1;
			seed[13] = 0;
			seed[14] = -50;
			seed[15] = 100;
			seed[16] = 0;
			seed[17] = 0;
			// 频偏的出厂种子是 0，真正进新格子时由 CreateBandModeSeed 换成当前值，
			// 这里保持确定性，别让这个静态函数去读运行期配置。
			seed[18] = 0;
			return MainForm.NormalizeModeState(seed, mode);
		}

		/// <summary>
		/// 统一补齐到最新快照长度。旧配置只有前 12 项时，新增项从当前运行配置
		/// 取一次初始值，此后每个波段、每个模式各存一份，不再互相覆盖。
		/// </summary>
		/// <summary>
		/// 每个解调模式允许的带宽区间。这是全文件唯一的口径：归一化按它钳位，
		/// 屏幕上的带宽数字框也按它设上下限。两处若各写一套，就会出现
		/// “快捷键能调到 146 千赫、存进配置却变成 200 千赫”这种自相矛盾。
		/// </summary>
		private static void GetModeBandwidthRange(DetectorType mode, out int minimum, out int maximum)
		{
			switch (mode)
			{
			case DetectorType.WFM:
				minimum = 100000;
				maximum = 250000;
				return;
			case DetectorType.NFM:
				minimum = 5000;
				maximum = 25000;
				return;
			case DetectorType.AM:
				minimum = 3000;
				maximum = 25000;
				return;
			case DetectorType.LSB:
			case DetectorType.USB:
				minimum = 500;
				maximum = 6000;
				return;
			case DetectorType.DSB:
				minimum = 3000;
				maximum = 12000;
				return;
			case DetectorType.CW:
				minimum = 100;
				maximum = 2000;
				return;
			default:
				minimum = 1000;
				maximum = 24000;
				return;
			}
		}

		private static bool IsModeBandwidthValid(DetectorType mode, int bandwidth)
		{
			int minimum;
			int maximum;
			MainForm.GetModeBandwidthRange(mode, out minimum, out maximum);
			return bandwidth >= minimum && bandwidth <= maximum;
		}

		/// <summary>
		/// 旧版本把其他波段的窄带宽范围套到了 WFM/AM 等模式上，配置里会留下
		/// 正好等于某个“非本模式波段”边界的值。只对全局模板做一次识别，
		/// 正常波段自己的模式快照不走这个修复。
		/// </summary>
		private static bool LooksLikeForeignBandBandwidth(DetectorType mode, int bandwidth)
		{
			for (int i = 0; i < MainForm._bandPresets.Length; i++)
			{
				MainForm.BandPreset band = MainForm._bandPresets[i];
				if (band.Mode != mode && (bandwidth == band.MinimumBandwidth || bandwidth == band.MaximumBandwidth))
				{
					return true;
				}
			}
			return false;
		}

		private static int[] NormalizeModeState(int[] state, DetectorType mode, bool repairGlobalBandwidth = false)
		{
			int[] normalized = new int[MainForm.FavoriteStateLength];
			int[] defaults = MainForm.GetDefaultModeStateRaw(mode);
			Array.Copy(defaults, normalized, Math.Min(defaults.Length, normalized.Length));
			if (state != null && state.Length > 0)
			{
				Array.Copy(state, normalized, Math.Min(state.Length, normalized.Length));
			}
			int rangeMinimum;
			int rangeMaximum;
			MainForm.GetModeBandwidthRange(mode, out rangeMinimum, out rangeMaximum);
			if (repairGlobalBandwidth
				&& (!MainForm.IsModeBandwidthValid(mode, normalized[0])
					|| MainForm.LooksLikeForeignBandBandwidth(mode, normalized[0])))
			{
				// 只有旧版全局模板被别的波段污染时才退回模式默认值。
				normalized[0] = defaults[0];
			}
			else if (normalized[0] <= 0)
			{
				// 0 或负数只可能来自损坏的配置，按默认值处理。
				normalized[0] = defaults[0];
			}
			else if (normalized[0] < rangeMinimum)
			{
				// 波段自己的格子：越界只钳到边界，绝不再改成模式默认值。
				// 用户听到的、存下的、下次恢复的必须是同一个数。
				normalized[0] = rangeMinimum;
			}
			else if (normalized[0] > rangeMaximum)
			{
				normalized[0] = rangeMaximum;
			}
			if (state == null || state.Length <= 12)
			{
				normalized[12] = Utils.GetBooleanSetting("fmStereo", true) ? 1 : 0;
			}
			if (state == null || state.Length <= 13)
			{
				normalized[13] = Utils.GetBooleanSetting("filterAudio", false) ? 1 : 0;
			}
			if (state == null || state.Length <= 14)
			{
				normalized[14] = Utils.GetIntSetting("agcThreshold", -50);
			}
			if (state == null || state.Length <= 15)
			{
				normalized[15] = Utils.GetIntSetting("agcDecay", 100);
			}
			if (state == null || state.Length <= 16)
			{
				normalized[16] = Utils.GetIntSetting("agcSlope", 0);
			}
			if (state == null || state.Length <= 17)
			{
				normalized[17] = Utils.GetBooleanSetting("agcHang", false) ? 1 : 0;
			}
			if (state == null || state.Length <= 18)
			{
				// 旧配置只有 18 项时的迁移：那时频偏还是全机一份，就按读到的那个数填，
				// 用户升级后第一耳朵听到的校正值和升级前一模一样。
				normalized[18] = MainForm.NormalizePpm(Utils.GetIntSetting(MainForm.PpmSettingKey, 0));
			}
			return normalized;
		}

		private static int[] CloneModeState(int[] state, DetectorType mode)
		{
			if (state == null || state.Length < MainForm.LegacyModeStateLength)
			{
				return null;
			}
			return MainForm.NormalizeModeState(state, mode);
		}

		/// <summary>
		/// 取目标波段、目标解调模式自己的快照。存储维度是"波段 × 解调模式"，
		/// 每个格子只被所属波段读写：缺格子时按本波段自己的定义生成一份并立即落表，
		/// 因此任何波段、任何模式的参数都不会从别的波段借值。
		/// </summary>
		private int[] GetBandModeState(int index, DetectorType mode)
		{
			MainForm.BandRuntimeState runtimeState = this.GetOrCreateBandRuntimeState(index);
			int[] state;
			if (runtimeState.ModeStates.TryGetValue(mode, out state))
			{
				int[] clone = MainForm.CloneModeState(state, mode);
				if (clone != null)
				{
					return clone;
				}
			}
			// 本波段第一次用到这个模式：按本波段自己的定义生成一份，并立刻写进本波段的表。
			// 绝不回读按模式共享的全局表——那一份是所有波段共用的唯一格子，读它就是在串台。
			int[] seed = this.CreateBandModeSeed(index, mode);
			runtimeState.ModeStates[mode] = seed;
			return (int[])seed.Clone();
		}

		/// <summary>
		/// 一个波段第一次使用某个解调模式时的初始快照。基数取该模式的默认值，
		/// 只有本波段原生模式的带宽再按本波段自己的上下限收一次，因此每个波段的
		/// 初始值只由它在波段表里的定义决定，与任何其他波段曾经调过什么都不相干。
		/// </summary>
		private int[] CreateBandModeSeed(int index, DetectorType mode)
		{
			int[] seed = MainForm.GetDefaultModeStateSeed(mode);
			// 这一格从没用过：频偏不从 0 起步，而是继承当前正在用的值。
			// 否则每进一个新波段校正就归零，用户得凭听感从零再找一遍——这是最贵的操作。
			seed[18] = MainForm.NormalizePpm(this._ppmCorrection);
			if (index >= 0 && index < MainForm._bandPresets.Length)
			{
				MainForm.BandPreset band = MainForm._bandPresets[index];
				if (band.Mode == mode)
				{
					seed[0] = Math.Max(band.MinimumBandwidth, Math.Min(band.MaximumBandwidth, seed[0]));
				}
			}
			if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("BAND SEED idx=" + index + " mode=" + mode + " bw=" + seed[0]
					+ " curBand=" + this._activeBandIndex
					+ " curMode=" + (this._vfo == null ? "null" : this._vfo.DetectorType.ToString()));
			}
			return seed;
		}

		private int[] GetDefaultModeState(DetectorType mode)
		{
			return MainForm.NormalizeModeState(MainForm.GetDefaultModeStateRaw(mode), mode);
		}

		private void SaveBandModeState(int index, DetectorType mode, int[] state)
		{
			int[] clone = MainForm.CloneModeState(state, mode);
			if (clone == null)
			{
				return;
			}
			if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("BAND SAVE idx=" + index + " mode=" + mode + " bw=" + clone[0]
					+ " squelch=" + clone[4] + " thr=" + clone[3]
					+ " curBand=" + this._activeBandIndex + " curMode=" + (this._vfo == null ? "null" : this._vfo.DetectorType.ToString())
					+ " freq=" + this.Frequency);
			}
			MainForm.BandRuntimeState runtimeState = this.GetOrCreateBandRuntimeState(index);
			runtimeState.ActiveMode = mode;
			runtimeState.ModeStates[mode] = clone;
		}

		private void SaveCurrentBandState()
		{
			if (this._initializing || this._vfo == null || this._activeBandIndex < 0 || this._activeBandIndex >= MainForm._bandPresets.Length)
			{
				return;
			}
			this.SaveBandModeState(this._activeBandIndex, this._vfo.DetectorType, this.GetModeState());
		}

		private void ApplyBandPreset(int index, bool silent = false)
		{
			if (index < 0 || index >= MainForm._bandPresets.Length)
			{
				return;
			}
			MainForm.BandPreset band = MainForm._bandPresets[index];
			// 巡听进行中切波段：必须在这里、在新波段开口之前就收掉巡听。
			// 以前靠巡听定时器下一拍发现频率变了再停，日志里（12-23 19:46:10 等）成了
			// 「新波段先念一句，25 毫秒后被『已停止巡听，停在第 8 个，旧频率』打断」：
			// 新波段的模式带宽没念全，还报一个已经不在的旧频率。
			// 这里收摊不播报，把「已停止巡听」并进新波段那一句的开头，一条念完。
			bool tourWasActive = this._tourActive || this._tourListening;
			if (!silent && tourWasActive)
			{
				this.StopListenTour(false, false, "band");
			}
			// 离开当前波段前只保存这个波段自己的参数；这些值不写入按解调模式共享的表。
			this.SaveCurrentBandState();
			this.SnapshotCurrentBandFrontendState();
			MainForm.BandRuntimeState runtimeState = this.GetOrCreateBandRuntimeState(index);
			int bandVersion = ++this._bandTransitionVersion;
			int bandwidthVersion = ++this._modeBandwidthVersion;
			// 进波段一律用波段表给这个波段定的原生模式。记住的“上次用的模式”只用来
			// 决定进去之后按 Ctrl+Shift+字母 时各自的参数格子，不能决定波段以哪个模式开场，
			// 否则在 28 兆试过一次 WFM，这个业余段就永远开着 WFM。
			DetectorType targetMode = band.Mode;
			RadioButton modeButton = this.FindModeRadioButton(targetMode);
			if (modeButton == null)
			{
				this._accessibilityAnnouncer.Announce("波段模式不可用", false);
				return;
			}
			int[] targetState = this.GetBandModeState(index, targetMode);
			// 记下切换前的频偏，播报时才能说清"为什么声音变了"。
			// 必须取在 SelectModeRadioButton 之前：那一步就会把新格子的值装上。
			int ppmBefore = this._ppmCorrection;
			int previousBandIndex = this._activeBandIndex;
			bool suppressBandConstraint = this._suppressBandConstraint;
			bool suppressModeBandwidthEnforce = this._suppressModeBandwidthEnforce;
			this._suppressBandConstraint = true;
			this._suppressModeBandwidthEnforce = true;
			this._bandStateApplicationIndex = index;
			this._bandStateApplicationState = targetState;
			try
			{
				// 先无干扰地完成模式切换；旧波段范围不能钳住新模式的默认状态。
				if (modeButton.Checked && this._vfo.DetectorType != targetMode)
				{
					modeButton.Checked = false;
				}
				this.SelectModeRadioButton(modeButton);
			}
			finally
			{
				this._suppressBandConstraint = suppressBandConstraint;
				this._suppressModeBandwidthEnforce = suppressModeBandwidthEnforce;
				this._bandStateApplicationIndex = -1;
				this._bandStateApplicationState = null;
			}
			if (!modeButton.Checked || this._vfo.DetectorType != targetMode)
			{
				this._activeBandIndex = previousBandIndex;
				this._accessibilityAnnouncer.Announce("波段解调模式切换失败，未改变波段", false);
				return;
			}
			bool suppressStateConstraint = this._suppressBandConstraint;
			this._suppressBandConstraint = true;
			try
			{
				// 单选按钮已切换解调器；这里重放目标波段自己的快照，
				// 防止控件中间态或其他波段的参数残留。
				this.SetModeState(targetState);
			}
			finally
			{
				this._suppressBandConstraint = suppressStateConstraint;
			}
			this._activeBandIndex = index;
			this.RestoreBandVolumeForActiveBand();

			int bandwidth = this.ConstrainBandwidthForActiveBand(this.FilterBandwidth);
			this.FilterBandwidth = bandwidth;
			this.ApplyBandwidthToViews();
			this.SaveCurrentBandState();
			// 静默应用（全频段扫描）：只跳过播报和这个“用户动过带宽”的标记，
			// 其余语义一字不改——带宽钳位、快照恢复、参数回存都必须照做。
			if (!silent)
			{
				this._bandwidthUserAdjusted = true;
			}
			if (this.IsHandleCreated)
			{
				this.BeginInvoke(new MethodInvoker(delegate
				{
					if (this._bandTransitionVersion == bandVersion
						&& this._modeBandwidthVersion == bandwidthVersion
						&& this._activeBandIndex == index)
					{
						this.EnforceModeBandwidth(targetMode, bandwidth);
					}
				}));
			}

			this.SetFrequency(band.MinimumFrequency, false);
			this.RestoreBandFrontendStateForActiveBand();
			long actualFrequency = this.Frequency;
			// 和快捷键切模式共用同一份文本：波段名，频率，模式，带宽，关键参数。
			// 参数刚刚由 SetModeState(targetState) 整份应用过，念的就是生效的那一份。
			// 波段名前面不再加“波段”二字，念起来更短。
			string text = this.AppendPpmChangeText(this.BuildBandModeStateText(), ppmBefore);
			if (!silent && tourWasActive)
			{
				text = "已停止巡听。" + text;
			}
			if (actualFrequency != band.MinimumFrequency)
			{
				text += "，已按设备范围调整";
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("BAND APPLY idx=" + index + " mode=" + targetMode
					+ " freq=" + actualFrequency + " bandwidth=" + this.FilterBandwidth
					+ (silent ? " silent=1" : string.Empty)
					+ " text=" + text);
			}
			if (!silent)
			{
				this._accessibilityAnnouncer.Announce(text, false);
			}
		}

		private void SelectModeRadioButton(RadioButton target)
		{
			if (target == null)
			{
				return;
			}
			RadioButton[] buttons = new RadioButton[]
			{
				this.wfmRadioButton,
				this.nfmRadioButton,
				this.amRadioButton,
				this.lsbRadioButton,
				this.usbRadioButton,
				this.dsbRadioButton,
				this.cwRadioButton,
				this.rawRadioButton
			};
			for (int i = 0; i < buttons.Length; i++)
			{
				if (buttons[i] != null && buttons[i] != target && buttons[i].Checked)
				{
					buttons[i].Checked = false;
				}
			}
			if (!target.Checked)
			{
				target.Checked = true;
			}
		}

		private long ConstrainFrequencyForActiveBand(long frequency)
		{
			if (this._suppressBandConstraint || this._activeBandIndex < 0 || this._activeBandIndex >= MainForm._bandPresets.Length)
			{
				return frequency;
			}
			MainForm.BandPreset band = MainForm._bandPresets[this._activeBandIndex];
			// 钳到最近的边界，不回弹到波段下限：回弹时按一下右就飞回起点，
			// 108.000 这种端点永远坐不到，记频点、量音量都会被这一跳打断。
			// 手打频率要跨波段走的是 ApplyFrequencyInput，不受这里影响。
			return Math.Max(band.MinimumFrequency, Math.Min(band.MaximumFrequency, frequency));
		}

		private int ConstrainBandwidthForActiveBand(int bandwidth)
		{
			if (this._suppressBandConstraint || this._activeBandIndex < 0 || this._activeBandIndex >= MainForm._bandPresets.Length)
			{
				return bandwidth;
			}
			MainForm.BandPreset band = MainForm._bandPresets[this._activeBandIndex];
			if (this._vfo == null || this._vfo.DetectorType != band.Mode)
			{
				// 波段的带宽范围只描述该波段自己的模式。例如 28 兆赫业余10米
				// 的 2.4–3 千赫范围只约束 USB；临时切到 WFM、AM 时不能套用。
				return bandwidth;
			}
			return Math.Max(band.MinimumBandwidth, Math.Min(band.MaximumBandwidth, bandwidth));
		}

		private void AdjustTunedFrequency(int direction, bool fine)
		{
			long step = (long)this._stepSize;
			if (step <= 0L && this.stepSizeComboBox != null)
			{
				step = MainForm.ParseStepSize(this.stepSizeComboBox.Text);
			}
			if (step <= 0L)
			{
				step = 1000L;
			}
			// 精调：在已经解析出的步进上再细分成十分之一，最小一赫。
			// 步进本来就只有十赫或更小时不再细分，否则除法会把步长抹成零。
			if (fine && step > 10L)
			{
				step = Math.Max(1L, step / 10L);
			}
			long previous = this.vfoFrequencyEdit.Frequency;
			long requestedTarget = previous + (long)direction * step;
			long target = this.ConstrainFrequencyForActiveBand(requestedTarget);
			this.SetFrequency(target, false);
			long current = this.vfoFrequencyEdit.Frequency;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT TUNE dir=" + direction + " step=" + step + " fine=" + (fine ? "1" : "0") + " from=" + previous + " to=" + current);
			}
			if (current == previous)
			{
				// 没动就是被波段边界钳住了。以前这里念“频率未变化，当前 X”，可按住不放时
				// 每 30 毫秒一次按键都会重置播报定时器，这句永远轮不到出声——实测最长一次
				// 按住 12.8 秒按了 388 下，全程一句都没有，松手才知道到底了。
				// 改成第一次就立即提示，同方向继续按保持安静。
				if (target == requestedTarget)
				{
					return;
				}
				int edgeTick = Environment.TickCount;
				if (this._tuneEdgeHintDir == direction && edgeTick - this._tuneEdgeHintTick < MainForm.TuneEdgeHintHoldMs)
				{
					return;
				}
				this._tuneEdgeHintDir = direction;
				this._tuneEdgeHintTick = edgeTick;
				this._accessibilityAnnouncer.Announce("到头 " + MainForm.FormatFrequencyForBand(current), false);
				return;
			}
			this._tuneEdgeHintDir = 0;
			// 只念频率。方向和步长都是用户自己按出来的，没必要复述：原来“已调高 1 千赫，
			// 当前 90点678兆赫”20 个字，按实测 87 毫秒每字要念 1.7 秒；快速换台时几条语音
			// 会叠在一起，把弱信号该有的安静时间占掉了。现在缩到“90点678兆赫”，0.8 秒念完。
			// 跨 24 兆赫时的采样切换提示照旧拼在后面——那是状态变化，不能省。
			string samplingHint = this.DescribeSamplingSwitchHint();
			string text = this._accessibilityAnnouncer.FormatFrequencyFine(current) + (samplingHint == null ? string.Empty : samplingHint);
			this._accessibilityAnnouncer.AnnounceDelayed(text, MainForm.ShortcutAnnounceDelayMs);
		}

		private void AdjustFrequencyStep(int direction)
		{
			if (this.stepSizeComboBox == null || this.stepSizeComboBox.Items.Count == 0)
			{
				this._accessibilityAnnouncer.Announce("频率步进不可用", false);
				return;
			}
			int previousIndex = this.stepSizeComboBox.SelectedIndex;
			if (previousIndex < 0)
			{
				previousIndex = this.stepSizeComboBox.Items.IndexOf(this.stepSizeComboBox.Text);
			}
			if (previousIndex < 0)
			{
				previousIndex = 0;
			}
			long frequencyBeforeStep = this.Frequency;
			int nextIndex = Math.Max(0, Math.Min(this.stepSizeComboBox.Items.Count - 1, previousIndex + direction));
			if (nextIndex != this.stepSizeComboBox.SelectedIndex)
			{
				this.stepSizeComboBox.SelectedIndex = nextIndex;
			}
			int step = MainForm.ParseStepSize(this.stepSizeComboBox.Text);
			bool atBoundary = nextIndex == previousIndex
				&& ((direction > 0 && previousIndex >= this.stepSizeComboBox.Items.Count - 1)
					|| (direction < 0 && previousIndex <= 0));
			string stepText = (step > 0) ? MainForm.FormatFrequencyStep(step) : this.stepSizeComboBox.Text;
			string text;
			if (atBoundary)
			{
				text = (direction > 0 ? "最大步进 " : "最小步进 ") + stepText;
			}
			else
			{
				text = "步进 " + stepText;
			}
			long frequencyAfterStep = this.Frequency;
			if (frequencyAfterStep != frequencyBeforeStep)
			{
				text += "，" + this._accessibilityAnnouncer.FormatFrequencyFine(frequencyAfterStep);
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT STEP dir=" + direction + " index=" + nextIndex + " step=" + step);
			}
			this._accessibilityAnnouncer.AnnounceDelayed(text, MainForm.ShortcutAnnounceDelayMs);
		}

		/// <summary>
		/// F3 / F4：音量按 1 分贝递增递减。除自动重复节流外，还补上两端边界播报，
		/// 否则值顶到 60 之后继续按只会重复念同一个数字，听不出"已经到顶"。
		/// </summary>
		private void AdjustVolumeForKeyboard(int direction)
		{
			if (this.audioGainTrackBar == null)
			{
				this._accessibilityAnnouncer.Announce("音量不可用", false);
				return;
			}
			if (this.unityGainCheckBox != null && this.unityGainCheckBox.Checked)
			{
				this._accessibilityAnnouncer.Announce("单位增益已开启，音量不可调", false);
				return;
			}
			int now = Environment.TickCount;
			if (this._volumeRepeatKey == direction && unchecked(now - this._volumeRepeatTick) < MainForm.VolumeRepeatGuardMs)
			{
				return;
			}
			this._volumeRepeatKey = direction;
			this._volumeRepeatTick = now;
			int minimum = this.audioGainTrackBar.Minimum;
			int maximum = this.audioGainTrackBar.Maximum;
			int current = this.audioGainTrackBar.Value;
			int next = Math.Max(minimum, Math.Min(maximum, current + direction));
			if (next != current)
			{
				this.audioGainTrackBar.Value = next;
			}
			string text;
			if (next == current && next >= maximum)
			{
				text = "音量 " + next + "，已达最大";
			}
			else if (next <= minimum)
			{
				text = "音量 " + next + "，已静音";
			}
			else
			{
				text = "音量 " + next;
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT VOLUME dir=" + direction + " from=" + current + " to=" + next + " min=" + minimum + " max=" + maximum);
			}
			// 到边界后继续按住，每条都即时播报会连成一串，这里压一层。闭锁键带上播报文本：
			// 静音端到达时说的就是「已静音」，与持续撞底时一字不差，两条自动并成一条；
			// 上限到达先说「音量六十」，撞墙时才补「已达最大」，两句都保留，信息不丢。
			if (next == current || next >= maximum || next <= minimum)
			{
				if (this.SuppressRepeatedWallAnnouncement("volume:" + direction + ":" + text))
				{
					return;
				}
			}
			else
			{
				this._wallAnnounceKey = null;
			}
			this._accessibilityAnnouncer.Announce(text, false);
		}

		/// <summary>
		/// Ctrl+Shift+Q：静噪开关。念出切换后的状态；开启时附带当前阈值。
		/// </summary>
		private void ToggleSquelchForKeyboard()
		{
			if (this.useSquelchCheckBox == null || this._vfo == null)
			{
				this._accessibilityAnnouncer.Announce("静噪不可用", false);
				return;
			}
			if (!MainForm.SupportsSquelch(this._vfo.DetectorType))
			{
				this._accessibilityAnnouncer.Announce("当前模式不支持静噪", false);
				return;
			}
			bool next = !this.useSquelchCheckBox.Checked;
			this.useSquelchCheckBox.Checked = next;
			string text = next ? ("静噪已开启，阈值 " + this.SquelchThreshold) : "静噪已关闭";
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT SQUELCH toggle=" + (next ? "1" : "0") + " threshold=" + this.SquelchThreshold);
			}
			this._accessibilityAnnouncer.Announce(text, false);
		}

		/// <summary>
		/// Ctrl+Shift+F5：开关自动增益（AGC）。WFM、RAW 等模式下控件不可用时
		/// 保持原状态并给出明确提示。
		/// </summary>
		private void ToggleAgcForKeyboard()
		{
			if (this.agcCheckBox == null)
			{
				this._accessibilityAnnouncer.Announce("自动增益不可用", false);
				return;
			}
			if (!this.agcCheckBox.Enabled)
			{
				this._accessibilityAnnouncer.Announce("当前模式不支持自动增益", false);
				return;
			}
			bool next = !this.agcCheckBox.Checked;
			this.agcCheckBox.Checked = next;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT AGC enabled=" + (next ? "1" : "0"));
			}
			this._accessibilityAnnouncer.Announce(next ? "自动增益已开启" : "自动增益已关闭", false);
		}

		/// <summary>
		/// 静噪阈值步进：粗调五（Ctrl+Shift+F3/F4），精调一（Shift+F1/F2）。
		/// 为什么不让粗调直接用一：范围 0 到 100，从 0 调到 100 要按一百次，实际没法用。
		/// </summary>
		private const int SquelchCoarseStep = 5;
		private const int SquelchFineStep = 1;

		/// <summary>
		/// Ctrl+Shift+F3 / F4 粗调、Shift+F1 / F2 精调，范围取控件的 0 到 100。
		/// 静噪关闭时只改显示值、不写 VFO（阈值保持 0），避免"开关显示关闭却实际生效"。
		/// 连按只念最终值，避免播报互相打断。
		/// </summary>
		private void AdjustSquelchForKeyboard(int direction, int step)
		{
			if (this.squelchNumericUpDown == null || this._vfo == null)
			{
				this._accessibilityAnnouncer.Announce("静噪阈值不可用", false);
				return;
			}
			if (!MainForm.SupportsSquelch(this._vfo.DetectorType))
			{
				this._accessibilityAnnouncer.Announce("当前模式不支持静噪", false);
				return;
			}
			int minimum = (int)this.squelchNumericUpDown.Minimum;
			int maximum = (int)this.squelchNumericUpDown.Maximum;
			int current = (int)this.squelchNumericUpDown.Value;
			int next = Math.Max(minimum, Math.Min(maximum, current + direction * step));
			bool enabled = this.useSquelchCheckBox != null && this.useSquelchCheckBox.Checked;
			if (next != current)
			{
				bool configuring = this._configuringSquelch;
				this._configuringSquelch = true;
				try
				{
					this.squelchNumericUpDown.Value = next;
				}
				finally
				{
					this._configuringSquelch = configuring;
				}
				if (enabled)
				{
					this._vfo.SquelchThreshold = next;
				}
				this.NotifyPropertyChanged("SquelchThreshold");
			}
			string text;
			if (next == current && next >= maximum)
			{
				text = "静噪阈值 " + next + "，已达最大";
			}
			else if (next == current && next <= minimum)
			{
				text = "静噪阈值 " + next + "，已达最小";
			}
			else
			{
				text = "静噪阈值 " + next;
				// AM 的阈值本来就是一格一分贝的线性刻度，只是整体平移了 150：
				// 0 对应负 150 分贝，100 对应负 50 分贝。念出等效分贝，才能和频谱上的底噪读数对上。
				// 窄带调频走的是另一套对数映射，没有等效分贝，第一次改阈值时提示一次就够。
				if (this._vfo != null && this._vfo.DetectorType == DetectorType.AM)
				{
					text += "，约" + MainForm.FormatDecibels(next - 150);
				}
				else if (this._vfo != null && this._vfo.DetectorType == DetectorType.NFM)
				{
					string fmHint = this.OnceHint("squelch-fm-scale", "。窄带调频的阈值不是分贝刻度，数值越大门限越高");
					if (fmHint != null)
					{
						text += fmHint;
					}
				}
			}
			// 撞墙那句原本只报「已达最大」，静噪关着的时候会漏掉「未开启」，
			// 用户会以为静噪正卡在 100 生效。改成三句都补一次状态。
			if (!enabled)
			{
				text += "，静噪未开启";
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT SQUELCH dir=" + direction + " step=" + step + " current=" + current + " next=" + next + " enabled=" + (enabled ? "1" : "0") + " vfo=" + this._vfo.SquelchThreshold);
			}
			// 顶到 0 或 100 后继续按住，防抖首沿仍会每 250 毫秒念一遍，这里再压一层。
			if (next == current)
			{
				if (this.SuppressRepeatedWallAnnouncement("squelch:" + direction + ":" + next))
				{
					return;
				}
			}
			else
			{
				this._wallAnnounceKey = null;
			}
			this._accessibilityAnnouncer.Announce(text, true);
		}

		/// <summary>
		/// 从配置读取收藏电台。每项形如 "频率:模式:设置:台名"，例如
		/// "97100000:WFM:200000|0|1|30|1|0|1|0|0|0|0|0:中央台"。
		/// 只写频率、只写频率加模式、只写频率加设置的旧项也认，缺什么就按缺省处理。
		/// 台名固定是第 4 段：旧版程序读到多出来的这一段会忽略，
		/// 新版读到旧行则名字为空，两个方向都不会让整行解析失败。
		/// 频率是唯一键：加载时同频率的多条按覆盖处理（后面的赢），
		/// 再按频率升序排序，排序是为了让 Ctrl+Shift+, / . 的跳转顺序可预期。
		/// </summary>
		private void LoadFavoriteStations()
		{
			this._favoriteStations.Clear();
			// 收藏已经搬进程序目录的中文文件夹，这里优先读文件；
			// 只有文件还没生成时才回退到旧配置键，并在读的过程中完成迁移。
			string text = this.ReadFavoriteStationsText();
			if (string.IsNullOrEmpty(text))
			{
				return;
			}
			string[] array = MainForm.SplitFavoriteEntries(text);
			for (int i = 0; i < array.Length; i++)
			{
				MainForm.FavoriteStation station;
				if (!MainForm.TryParseFavoriteEntry(array[i], out station))
				{
					continue;
				}
				int duplicateIndex = this.FindFavoriteIndex(station.Frequency);
				if (duplicateIndex >= 0)
				{
					// 同一频率出现多条时按「覆盖」处理：后面的覆盖前面的。
					// 覆盖语义贯穿全部路径——收藏时覆盖、加载时也覆盖，
					// 配置里永远不会留下同一频率的两份记录。
					// 让后面的赢是因为配置文件按顺序写入，越靠后越新。
					this._favoriteStations.RemoveAt(duplicateIndex);
				}
				this._favoriteStations.Add(station);
			}
			this.SortFavoriteStations();
		}

		/// <summary>
		/// 解析一行收藏：频率:模式:设置:台名。只写频率、只写频率加模式的旧行也认，
		/// 缺什么按缺省处理；频率读不出或不是正数就返回 false，调用方跳过这一行。
		/// 加载收藏和导入收藏共用这一份，两边的认法才不会分叉。
		/// </summary>
		private static bool TryParseFavoriteEntry(string entry, out MainForm.FavoriteStation station)
		{
			station = default(MainForm.FavoriteStation);
			entry = (entry == null) ? string.Empty : entry.Trim();
			if (entry.Length == 0)
			{
				return false;
			}
			string[] parts = entry.Split(':');
			long frequency;
			if (!long.TryParse(parts[0].Trim(), out frequency) || frequency <= 0L)
			{
				return false;
			}
			station.Frequency = frequency;
			station.Mode = DetectorType.NFM;
			station.HasMode = false;
			if (parts.Length > 1)
			{
				DetectorType mode;
				string token = parts[1].Trim();
				if (token.Length > 0 && Enum.TryParse<DetectorType>(token, true, out mode) && Enum.IsDefined(typeof(DetectorType), mode))
				{
					station.Mode = mode;
					station.HasMode = true;
				}
			}
			if (parts.Length > 2)
			{
				station.State = MainForm.ParseFavoriteState(parts[2], station.Mode);
			}
			// 台名固定取第 4 段。正常写入的名字不可能带冒号（输入时已拦下），
			// 手改带冒号也只会被截到第一个冒号之前，不至于让整行读不出来。
			if (parts.Length > 3)
			{
				station.Name = MainForm.SanitizeFavoriteName(parts[3]);
			}
			return true;
		}

		/// <summary>
		/// 波段参数按“波段序号 + 解调模式”分别保存。活动模式前加 *，
		/// 这样重新启动后每个波段仍恢复自己上次使用的模式和参数。
		/// </summary>
		private void LoadBandRuntimeStates()
		{
			this._bandRuntimeStates.Clear();
			string text = Utils.GetStringSetting(MainForm.BandStatesSettingKey, string.Empty);
			if (string.IsNullOrEmpty(text))
			{
				return;
			}
			// 旧版波段快照没有格式标记。只在第一次读取旧格式时修复曾被其他
			// 波段带宽边界污染的跨模式值；新版本保存后不再反复重置用户选择。
			bool repairLegacyBandwidth = !text.StartsWith("v2;", StringComparison.Ordinal);
			string[] entries = text.Split(';');
			for (int i = 0; i < entries.Length; i++)
			{
				string entry = entries[i].Trim();
				if (entry.Length == 0)
				{
					continue;
				}
				string[] parts = entry.Split(':');
				if (parts.Length != 3)
				{
					continue;
				}
				bool active = parts[1].StartsWith("*", StringComparison.Ordinal);
				string modeToken = active ? parts[1].Substring(1) : parts[1];
				int bandIndex;
				int modeValue;
				if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out bandIndex)
					|| bandIndex < 0
					|| bandIndex >= MainForm._bandPresets.Length
					|| !int.TryParse(modeToken, NumberStyles.Integer, CultureInfo.InvariantCulture, out modeValue)
					|| !Enum.IsDefined(typeof(DetectorType), modeValue))
				{
					continue;
				}
				DetectorType mode = (DetectorType)modeValue;
				int[] state = MainForm.ParseFavoriteState(parts[2], mode);
				if (state == null)
				{
					continue;
				}
				if (repairLegacyBandwidth
					&& mode != MainForm._bandPresets[bandIndex].Mode
					&& MainForm.LooksLikeForeignBandBandwidth(mode, state[0]))
				{
					state[0] = MainForm.GetDefaultModeStateRaw(mode)[0];
				}
				MainForm.BandRuntimeState runtimeState = this.GetOrCreateBandRuntimeState(bandIndex);
				runtimeState.ModeStates[mode] = state;
				if (active)
				{
					runtimeState.ActiveMode = mode;
				}
			}
		}

		private void SaveBandRuntimeStates()
		{
			StringBuilder stringBuilder = new StringBuilder("v2;");
			for (int i = 0; i < MainForm._bandPresets.Length; i++)
			{
				MainForm.BandRuntimeState runtimeState;
				if (!this._bandRuntimeStates.TryGetValue(i, out runtimeState) || runtimeState == null)
				{
					continue;
				}
				foreach (KeyValuePair<DetectorType, int[]> pair in runtimeState.ModeStates)
				{
					int[] normalizedState = MainForm.CloneModeState(pair.Value, pair.Key);
					if (normalizedState == null)
					{
						continue;
					}
					stringBuilder.Append(i).Append(':');
					if (pair.Key == runtimeState.ActiveMode)
					{
						stringBuilder.Append('*');
					}
					stringBuilder.Append((int)pair.Key).Append(':');
					stringBuilder.Append(MainForm.FormatFavoriteState(normalizedState)).Append(';');
				}
			}
			Utils.SaveSetting(MainForm.BandStatesSettingKey, stringBuilder.ToString());
		}

		/// <summary>
		/// 解析一条设置快照。旧版 12 项到当前 19 项都接受；旧版缺的末尾字段
		/// 按目标模式补齐默认值，不能因为升级丢失整条收藏或波段参数。
		/// </summary>
		private static int[] ParseFavoriteState(string token, DetectorType mode)
		{
			string[] array = token.Trim().Split('|');
			if (array.Length < MainForm.LegacyModeStateLength || array.Length > MainForm.FavoriteStateLength)
			{
				return null;
			}
			int[] state = new int[array.Length];
			for (int i = 0; i < array.Length; i++)
			{
				if (!int.TryParse(array[i].Trim(), out state[i]))
				{
					return null;
				}
			}
			return MainForm.NormalizeModeState(state, mode);
		}

		/// <summary>把设置快照拼成竖线分隔的一串，和 ParseFavoriteState 成对使用。</summary>
		private static string FormatFavoriteState(int[] state)
		{
			if (state == null || state.Length != MainForm.FavoriteStateLength)
			{
				return null;
			}
			string[] array = new string[state.Length];
			for (int i = 0; i < state.Length; i++)
			{
				array[i] = state[i].ToString();
			}
			return string.Join("|", array);
		}

		/// <summary>
		/// 读文件时洗名字：去掉控制字符（换行、制表符会让一行收藏裂成两行）、
		/// 去首尾空白、超长截断。这里只修不报错——一条脏名字不该让整个收藏读不出来，
		/// 用户输入那一侧由对话框把关，报错时人能立刻改。
		/// </summary>
		private static string SanitizeFavoriteName(string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				return string.Empty;
			}
			StringBuilder stringBuilder = new StringBuilder(name.Length);
			for (int i = 0; i < name.Length; i++)
			{
				char c = name[i];
				if (!char.IsControl(c))
				{
					stringBuilder.Append(c);
				}
			}
			string text = stringBuilder.ToString().Trim();
			if (text.Length > MainForm.FavoriteNameMaxLength)
			{
				text = text.Substring(0, MainForm.FavoriteNameMaxLength);
			}
			return text;
		}

		/// <summary>
		/// 检查用户输入的台名。返回 null 表示可以落盘（空串表示删除名字），
		/// 否则返回一句能直接念给用户听的原因。
		/// 冒号是收藏文件的字段分隔符；英文逗号在旧格式里是条目分隔符
		/// （WriteFavoriteStationsText 至今仍按逗号拆行），名字里带它会把一条拆成两条。
		/// 对话框是独立类，拿不到 private 成员，所以这里必须是 internal。
		/// </summary>
		internal static string CheckFavoriteName(string raw, out string normalized)
		{
			normalized = string.Empty;
			string text = (raw == null) ? string.Empty : raw.Trim();
			if (text.Length == 0)
			{
				return null;
			}
			if (text.IndexOf(':') >= 0)
			{
				return "名字里不能有英文冒号，那是收藏文件的字段分隔符";
			}
			if (text.IndexOf(',') >= 0)
			{
				return "名字里不能有英文逗号，收藏文件用逗号分隔旧格式条目，会把一条拆成两条";
			}
			for (int i = 0; i < text.Length; i++)
			{
				if (char.IsControl(text[i]))
				{
					return "名字里不能有换行或制表符";
				}
			}
			if (text.Length > MainForm.FavoriteNameMaxLength)
			{
				return "名字最多 " + MainForm.FavoriteNameMaxLength + " 个字，现在 " + text.Length + " 个";
			}
			normalized = text;
			return null;
		}

		/// <summary>有名字就念「名字，频率」，没名字只念频率。</summary>
		private static string DescribeFavoriteTitle(string name, string frequencyText)
		{
			if (string.IsNullOrEmpty(name))
			{
				return frequencyText;
			}
			return name + "，" + frequencyText;
		}

		/// <summary>
		/// 把收藏列表写回程序目录的收藏电台文件。每次增删后立即调用，不等退出，
		/// 避免程序异常终止时丢掉刚收藏的电台。
		/// </summary>
		private void SaveFavoriteStations()
		{
			if (this._favoritesLoadFailed)
			{
				// 读失败那次 _favoriteStations 是空的，照常写回等于用「表头 + 零条」覆盖用户原有的收藏。
				// 宁可这次改动不落盘：文件可能只是被别的程序占着，下次启动还能读出来。
				if (!this._favoritesSaveSkippedAnnounced && this._accessibilityAnnouncer != null)
				{
					this._favoritesSaveSkippedAnnounced = true;
					this._accessibilityAnnouncer.Announce("收藏文件这次没读出来，改动不会保存，原文件没动", false);
				}
				return;
			}
			string[] array = new string[this._favoriteStations.Count];
			for (int i = 0; i < this._favoriteStations.Count; i++)
			{
				array[i] = MainForm.FormatFavoriteStationLine(this._favoriteStations[i]);
			}
			if (this.WriteFavoriteStationsText(string.Join("\n", array)))
			{
				return;
			}
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Announce("收藏已改，但保存到收藏电台文件失败，重启后可能丢失", false);
			}
		}

		/// <summary>
		/// 一条收藏写成文件里的一行：频率:模式:设置:台名。台名接在第 4 段，
		/// 缺的段用冒号补齐，读回时按位置取；名字为空就一个字都不多写，
		/// 没起过名的收藏行保持原来的三段形状。存盘与导出共用这一份。
		/// </summary>
		private static string FormatFavoriteStationLine(MainForm.FavoriteStation station)
		{
			StringBuilder text = new StringBuilder();
			text.Append(station.Frequency.ToString());
			if (station.HasMode)
			{
				text.Append(':').Append(station.Mode.ToString());
				string stateText = MainForm.FormatFavoriteState(station.State);
				if (stateText != null)
				{
					text.Append(':').Append(stateText);
				}
			}
			if (!string.IsNullOrEmpty(station.Name))
			{
				int segments = 1;
				for (int c = 0; c < text.Length; c++)
				{
					if (text[c] == ':')
					{
						segments++;
					}
				}
				while (segments < 4)
				{
					text.Append(':');
					segments++;
				}
				text.Append(station.Name);
			}
			return text.ToString();
		}

		/// <summary>比较两份设置快照是否完全一致；任一方为空都算不一致。</summary>
		private static bool IsSameFavoriteState(int[] left, int[] right)
		{
			if (left == null || right == null || left.Length != right.Length)
			{
				return false;
			}
			for (int i = 0; i < left.Length; i++)
			{
				if (left[i] != right[i])
				{
					return false;
				}
			}
			return true;
		}

		/// <summary>按频率查找收藏项，找不到返回 -1。</summary>
		private int FindFavoriteIndex(long frequency)
		{
			for (int i = 0; i < this._favoriteStations.Count; i++)
			{
				if (this._favoriteStations[i].Frequency == frequency)
				{
					return i;
				}
			}
			return -1;
		}

		/// <summary>按频率升序排列；频率相同时按模式名排，保证顺序稳定。</summary>
		private void SortFavoriteStations()
		{
			this._favoriteStations.Sort(delegate(MainForm.FavoriteStation left, MainForm.FavoriteStation right)
			{
				int num = left.Frequency.CompareTo(right.Frequency);
				if (num != 0)
				{
					return num;
				}
				return string.CompareOrdinal(left.Mode.ToString(), right.Mode.ToString());
			});
		}

		/// <summary>取解调模式对应的单选按钮，用于切换与取名。未知模式返回 null。</summary>
		private RadioButton FindModeRadioButton(DetectorType mode)
		{
			switch (mode)
			{
			case DetectorType.WFM:
				return this.wfmRadioButton;
			case DetectorType.NFM:
				return this.nfmRadioButton;
			case DetectorType.AM:
				return this.amRadioButton;
			case DetectorType.LSB:
				return this.lsbRadioButton;
			case DetectorType.USB:
				return this.usbRadioButton;
			case DetectorType.DSB:
				return this.dsbRadioButton;
			case DetectorType.CW:
				return this.cwRadioButton;
			case DetectorType.RAW:
				return this.rawRadioButton;
			default:
				return null;
			}
		}

		/// <summary>
		/// 当前实现只有 NFM 和 AM 的检波器提供静噪状态；其他模式即使保留了历史
		/// 复选框值，也不能把它当成有效设置播报或写回 VFO。
		/// </summary>
		private static bool SupportsSquelch(DetectorType mode)
		{
			return mode == DetectorType.NFM || mode == DetectorType.AM;
		}

		/// <summary>
		/// 取解调模式的中文名（"WFM 宽带调频"这种）。按钮没有无障碍名时退回按钮文字，
		/// 再不行就退回枚举名，保证播报里不会出现空字符串。
		/// </summary>
		private string DescribeDetectorType(DetectorType mode)
		{
			RadioButton radioButton = this.FindModeRadioButton(mode);
			if (radioButton == null)
			{
				return mode.ToString();
			}
			string text = radioButton.AccessibleName;
			if (string.IsNullOrEmpty(text))
			{
				text = radioButton.Text;
			}
			if (string.IsNullOrEmpty(text))
			{
				text = mode.ToString();
			}
			return text;
		}

		/// <summary>
		/// Ctrl+Shift+S：把当前频率、当前解调模式、以及该模式下的整套参数一起收藏。
		/// 同一频率重复收藏只更新已有条目、不新增——频率是唯一标识，
		/// 同一个频点存两条会让人数不清到底收藏了几个。
		/// 重复按 S 也是「把当前设置重新存一遍」的显式办法，改完带宽静噪再按一次即可。
		/// </summary>
		private void AddFavoriteStationForKeyboard()
		{
			long frequency = this.Frequency;
			DetectorType mode = this._vfo.DetectorType;
			int[] state = this.GetModeState();
			string shown = this._accessibilityAnnouncer.FormatFrequency(frequency);
			string modeName = this.DescribeDetectorType(mode);
			string summary = modeName + "，带宽 " + MainForm.FormatBandwidth(state[0]);
			int existingIndex = this.FindFavoriteIndex(frequency);
			if (existingIndex >= 0)
			{
				MainForm.FavoriteStation old = this._favoriteStations[existingIndex];
				if (old.HasMode && old.Mode == mode && MainForm.IsSameFavoriteState(old.State, state))
				{
					if (this._accessibilityAnnouncer.DiagEnabled)
					{
						this._accessibilityAnnouncer.Diag("FAVORITE ADD freq=" + frequency + " mode=" + mode + " result=existed count=" + this._favoriteStations.Count);
					}
					this._accessibilityAnnouncer.Announce(shown + " 已在收藏中，共 " + this._favoriteStations.Count + " 个", false);
					this.SyncFavoriteListCursorForFrequency(frequency);
					return;
				}
				MainForm.FavoriteStation updated = default(MainForm.FavoriteStation);
				updated.Frequency = frequency;
				updated.Mode = mode;
				updated.HasMode = true;
				updated.State = state;
				// 覆盖收藏时留住旧名字：改完带宽静噪再按一次 S 是常规操作，
				// 顺手把名字清掉等于每改一次设置就得重新起一次名。
				updated.Name = old.Name;
				this._favoriteStations[existingIndex] = updated;
				this.SaveFavoriteStations();
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("FAVORITE ADD freq=" + frequency + " mode=" + mode + " result=updated from=" + (old.HasMode ? old.Mode.ToString() : "none") + " count=" + this._favoriteStations.Count);
				}
				this._accessibilityAnnouncer.Announce("已更新收藏 " + MainForm.DescribeFavoriteTitle(old.Name, shown) + "，" + modeName + "，设置已一并保存，共 " + this._favoriteStations.Count + " 个", false);
				this.SyncFavoriteListCursorForFrequency(frequency);
				return;
			}
			MainForm.FavoriteStation station = default(MainForm.FavoriteStation);
			station.Frequency = frequency;
			station.Mode = mode;
			station.HasMode = true;
			station.State = state;
			station.Name = string.Empty;
			this._favoriteStations.Add(station);
			// 按收藏列表当前的排序方式重排（默认按频率），不是无条件按频率：
			// 列表里按名字排着又收藏了一个新台时，不能让整张表突然跳回频率序。
			this.ApplyFavoriteSort();
			this.SaveFavoriteStations();
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("FAVORITE ADD freq=" + frequency + " mode=" + mode + " state=" + MainForm.FormatFavoriteState(state) + " result=added count=" + this._favoriteStations.Count);
			}
			string addedText = "已收藏 " + shown + "，" + summary + "，设置已一并保存，共 " + this._favoriteStations.Count + " 个";
			// 提示必须先松修饰键：Ctrl 和 Shift 还按着的时候按 N 是 NFM 解调，不是命名。
			string nameHint = this.OnceHint("favorite-name", "。松掉 Ctrl 和 Shift 后单按 N 可以给它起名字");
			if (nameHint != null)
			{
				addedText += nameHint;
			}
			this._accessibilityAnnouncer.Announce(addedText, false);
			this.SyncFavoriteListCursorForFrequency(frequency);
		}

		/// <summary>
		/// Ctrl+Shift+Delete：删除当前频率的收藏。按精确频率匹配，
		/// 不在收藏里就明确告知，不做「删最近一个」这种猜测。
		/// </summary>
		private void RemoveFavoriteStationForKeyboard()
		{
			long frequency = this.Frequency;
			string shown = this._accessibilityAnnouncer.FormatFrequency(frequency);
			int index = this.FindFavoriteIndex(frequency);
			if (index < 0)
			{
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("FAVORITE REMOVE freq=" + frequency + " result=missing count=" + this._favoriteStations.Count);
				}
				this._accessibilityAnnouncer.Announce("当前 " + shown + " 不在收藏中，共 " + this._favoriteStations.Count + " 个", false);
				return;
			}
			// 删除按频率匹配，不看模式：用户站在 97.6 上按删除，想删的就是这个频点，
			// 当前模式恰好不同不该成为删不掉的理由。
			// 先取一份副本：从名单里删掉之后，就再也取不到那条的名字了。
			MainForm.FavoriteStation removed = this._favoriteStations[index];
			this._favoriteStations.RemoveAt(index);
			this.SaveFavoriteStations();
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("FAVORITE REMOVE freq=" + frequency + " result=removed count=" + this._favoriteStations.Count);
			}
			this._accessibilityAnnouncer.Announce("已删除收藏 " + MainForm.DescribeFavoriteTitle(removed.Name, shown) + "，剩余 " + this._favoriteStations.Count + " 个", false);
			this.SyncFavoriteListCursorForFrequency(frequency);
		}

		/// <summary>
		/// Ctrl+Shift+, / Ctrl+Shift+.：在上一个/下一个收藏之间循环跳转。
		/// 当前频率不在列表里时，向前找第一个更大的、向后找最后一个更小的；
		/// 到两端就绕回去，保证每次按键都有确定结果。
		/// 顺序是「先落频率、再切模式、补波段归属、套快照、再落一次频率」：
		/// 收藏可能落在别的波段，先落频率才不会被当前波段下限钳住；
		/// 模式会改采样率和可用范围，所以末尾带抑制再落一次，保证停在收藏的位置上。
		/// </summary>
		private void JumpFavoriteStationForKeyboard(int direction)
		{
			int count = this._favoriteStations.Count;
			if (count == 0)
			{
				this._accessibilityAnnouncer.Announce("收藏列表为空，先用 Ctrl 加 Shift 加 S 收藏当前频率", false);
				return;
			}
			long current = this.Frequency;
			int index = -1;
			if (direction > 0)
			{
				for (int i = 0; i < count; i++)
				{
					if (this._favoriteStations[i].Frequency > current)
					{
						index = i;
						break;
					}
				}
				if (index < 0)
				{
					index = 0;
				}
			}
			else
			{
				for (int i = count - 1; i >= 0; i--)
				{
					if (this._favoriteStations[i].Frequency < current)
					{
						index = i;
						break;
					}
				}
				if (index < 0)
				{
					index = count - 1;
				}
			}
			this.TuneToFavoriteStation(index, count, (direction > 0) ? "1" : "-1");
		}

		/// <summary>
		/// 跳到第 index 条收藏：落频率、切模式、补波段归属、套设置快照、再落一次频率。
		/// 从逗号句号那边抽出来，是因为收藏列表要按光标位置精确调谐，
		/// 而逗号句号是「找下一个比当前大的」。落地顺序只能有一份，
		/// 两处各写一遍迟早会分叉，出现「逐条跳过去和列表里空格调过去听感不一样」。
		/// diagDir 只进诊断日志：1 和 -1 来自逗号句号，list 来自收藏列表，
		/// 事后翻日志能一眼看出这次跳转是谁触发的。
		/// </summary>
		private void TuneToFavoriteStation(int index, int count, string diagDir)
		{
			MainForm.FavoriteStation station = this._favoriteStations[index];
			long current = this.Frequency;
			long target = station.Frequency;
			DetectorType modeBeforeJump = this._vfo.DetectorType;
			int bandBeforeJump = this._activeBandIndex;
			int ppmBeforeJump = this._ppmCorrection;
			// 收藏可能落在别的波段。顺序必须是「先落频率、再切模式、最后补波段归属」：
			// 先落频率，是因为 ConstrainFrequencyForActiveBand 会把跨波段的目标改写成
			// 当前波段下限（实测 88.794 兆被改成 526.5 千赫，等于按了没反应），
			// 所以这一段必须抑制波段约束；而先切模式也不行——模式切换会拿旧频率去识别
			// 波段，归属会停在原处，旧波段的参数反倒被写进新波段的格子。
			bool suppressBandConstraint = this._suppressBandConstraint;
			this._suppressBandConstraint = true;
			try
			{
				this.SetFrequency(target, false);
			}
			finally
			{
				this._suppressBandConstraint = suppressBandConstraint;
			}
			bool modeChanged = false;
			if (station.HasMode && modeBeforeJump != station.Mode)
			{
				RadioButton radioButton = this.FindModeRadioButton(station.Mode);
				if (radioButton != null && !radioButton.Checked)
				{
					// 直接置 Checked，走和用户点按钮/按快捷键完全相同的既有切换路径；
					// 这里不单独播报模式，统一放到最后一句里，避免读屏连报两段。
					radioButton.Checked = true;
					modeChanged = this._vfo.DetectorType != modeBeforeJump;
				}
			}
			// 模式切换那条路径会用当前频率识别波段：模式变了，归属已经在里面挪好；
			// 模式没变就没人做这件事，这里补一次。两种情况用同一个判据收口。
			bool bandChanged = this.ActivateBandForCurrentFrequency();
			if (!bandChanged && this._activeBandIndex != bandBeforeJump)
			{
				bandChanged = true;
			}
			// 模式切完后，界面短暂处在「这个模式上次的状态」上；紧接着用收藏里的快照覆盖，
			// 带宽、滤波器阶数、静噪、AGC、锁载波这些都回到收藏那一刻的样子。
			// 快照要等波段归属定下来再套，否则带宽会被旧波段的边界钳一次。
			bool stateRestored = false;
			if (station.HasMode && station.State != null && this._vfo.DetectorType == station.Mode)
			{
				this.SetModeState(station.State);
				stateRestored = true;
				// 收藏里的带宽是用户明确选定的，和手调带宽同义；置上这个标记，
				// 启动时那条「用户没动过带宽就恢复模式默认带宽」的兜底才不会把它顶掉。
				this._bandwidthUserAdjusted = true;
				// 模式切换那条路径会排一个延后的带宽压实（它用的是模式自己的带宽），
				// 这里再排一个，排在它后面执行，保证最后落下的是收藏里的带宽。
				if (this.IsHandleCreated)
				{
					DetectorType restoreMode = station.Mode;
					int restoreBandwidth = station.State[0];
					this.BeginInvoke(new MethodInvoker(delegate
					{
						this.EnforceModeBandwidth(restoreMode, restoreBandwidth);
					}));
				}
			}
			// 切模式会改采样率，个别前端会重算可用范围并重新钳一次频率；
			// 带抑制再落一次，保证最终停在收藏的位置上。
			this._suppressBandConstraint = true;
			try
			{
				this.SetFrequency(target, false);
			}
			finally
			{
				this._suppressBandConstraint = suppressBandConstraint;
			}
			long actual = this.Frequency;
			DetectorType actualMode = this._vfo.DetectorType;
			bool frequencyChanged = actual != current;
			// 有名字先念名字：跳过去时人先认「是不是我要的那个台」，频率是第二层信息。
			string text = "第 " + (index + 1) + " 个收藏，共 " + count + " 个，";
			if (!string.IsNullOrEmpty(station.Name))
			{
				text += station.Name + "，";
			}
			text += this._accessibilityAnnouncer.FormatFrequency(actual) + "，" + this.DescribeDetectorType(actualMode);
			text = this.AppendPpmChangeText(text, ppmBeforeJump);
			if (stateRestored)
			{
				text += "，带宽 " + MainForm.FormatBandwidth(this.FilterBandwidth);
				if (this.SquelchEnabled && (actualMode == DetectorType.NFM || actualMode == DetectorType.AM))
				{
					text += "，静噪阈值 " + this.SquelchThreshold;
				}
			}
			if (bandChanged && this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				// 跨波段跳完得报一句落在哪个波段，否则读屏用户只知道频率变了，
				// 不知道天线/模式所处的大环境已经换了。
				text += "，已进入 " + MainForm._bandPresets[this._activeBandIndex].Name;
			}
			if (modeChanged)
			{
				text += "，已切换解调模式";
			}
			if (frequencyChanged && actual != target)
			{
				text += "，已按当前频率范围调整";
			}
			if (!frequencyChanged && !modeChanged)
			{
				text += "，频率与模式均未变化";
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("FAVORITE JUMP dir=" + diagDir + " from=" + current + " target=" + target + " actual=" + actual + " storedMode=" + (station.HasMode ? station.Mode.ToString() : "none") + " mode=" + actualMode + " modeChanged=" + (modeChanged ? "1" : "0") + " state=" + (stateRestored ? "restored" : "none") + " name=" + (string.IsNullOrEmpty(station.Name) ? "-" : station.Name) + " bandwidth=" + this.FilterBandwidth + " squelch=" + this.SquelchThreshold + "/" + (this.SquelchEnabled ? "1" : "0") + " index=" + (index + 1) + "/" + count + " band=" + this._activeBandIndex + " bandChanged=" + (bandChanged ? "1" : "0"));
			}
			this._accessibilityAnnouncer.AnnounceDelayed(text, MainForm.ShortcutAnnounceDelayMs);
		}

		/// <summary>
		/// 带宽快捷键真正可用的区间：模式范围与当前波段的范围取交集。
		/// 为什么不能直接读控件的 Minimum/Maximum：那只是模式级（AM 是 3 到 25 千赫），
		/// 真正写下去时 ConstrainBandwidthForActiveBand 还会按波段再夹一次
		/// （中波 4.5 到 9 千赫、航空通信 8 到 25 千赫）。两者不一致的后果是：
		/// 按到波段的边界后继续按，值不再变化却也不报「已达最大」，只能听到同一个数字反复念。
		/// 波段模式与当前解调模式不同时不套用波段范围，与 ConstrainBandwidthForActiveBand 保持一致。
		/// </summary>
		private void GetEffectiveBandwidthRange(out int minimum, out int maximum)
		{
			minimum = (int)this.filterBandwidthNumericUpDown.Minimum;
			maximum = (int)this.filterBandwidthNumericUpDown.Maximum;
			if (this._suppressBandConstraint || this._activeBandIndex < 0
				|| this._activeBandIndex >= MainForm._bandPresets.Length || this._vfo == null)
			{
				return;
			}
			MainForm.BandPreset band = MainForm._bandPresets[this._activeBandIndex];
			if (this._vfo.DetectorType != band.Mode)
			{
				return;
			}
			minimum = Math.Max(minimum, band.MinimumBandwidth);
			maximum = Math.Min(maximum, band.MaximumBandwidth);
			if (maximum < minimum)
			{
				maximum = minimum;
			}
		}

		/// <summary>
		/// Ctrl+Shift+Home / End 粗调按当前带宽约 10%，Shift 精调按 1%；步长对齐播报精度，并保证结果可播报。
		/// Home 增大、End 减小；区间取解调模式与当前波段范围的交集（见 GetEffectiveBandwidthRange）。
		/// </summary>
		private void AdjustBandwidthForKeyboard(int direction, bool fine)
		{
			if (this.filterBandwidthNumericUpDown == null)
			{
				this._accessibilityAnnouncer.Announce("带宽不可用", false);
				return;
			}
			int current = this.FilterBandwidth;
			int minimum;
			int maximum;
			this.GetEffectiveBandwidthRange(out minimum, out maximum);
			// 精调按百分之一走，粗调十分之一。
			double ratio = fine ? 0.01 : 0.1;
			int delta;
			// 千赫以上的带宽只播报、也只保存到 0.1 千赫（100 赫），步长跟着对齐 100 赫：
			// 步长不对齐这个粒度时，写进去的 8910 会被编辑框文本往返拉回 8900：
			// 念的数和存下的数分家，到上限前一格还会原地打转（8990 反复被拉回 8900，永远报不出已达最大）。
			// 这一段算式原样保留，和 1.8.53 及以前逐值一致，不碰千赫以上的手感。
			if (current >= 1000)
			{
				delta = Math.Max(10, (int)Math.Round((double)current * ratio / 10.0) * 10);
				delta = Math.Max(100, (int)Math.Round((double)delta / 100.0) * 100);
			}
			else
			{
				// 千赫以下（等幅报 100 到 2000 赫这类窄带）文本本来就精确到 1 赫，步长按 1 赫取即可：
				// 以前硬凑 10 赫整，一百多赫一档精调粗调都是同一个 10 赫，五百赫时精调也只有 10 赫（2%），
				// 精调的百分之一根本体现不出来。这里只改千赫以下，边界处不会跳档。
				delta = Math.Max(1, (int)Math.Round((double)current * ratio));
			}
			int next = Math.Max(minimum, Math.Min(maximum, current + direction * delta));
			if (next != current)
			{
				this.FilterBandwidth = next;
				this._bandwidthUserAdjusted = true;
			}
			// 到顶到底要念出来，否则继续按只会重复同一个数值，听不出已经没有余量。
			string text;
			if (next == current && next >= maximum)
			{
				text = "带宽 " + MainForm.FormatBandwidth(next) + "，已达最大";
			}
			else if (next == current && next <= minimum)
			{
				text = "带宽 " + MainForm.FormatBandwidth(next) + "，已达最小";
			}
			else
			{
				text = "带宽 " + MainForm.FormatBandwidth(next);
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT BANDWIDTH dir=" + direction + " fine=" + (fine ? "1" : "0") + " current=" + current + " next=" + next + " min=" + minimum + " max=" + maximum);
			}
			// 撞墙闭锁：next 等于 current 只可能发生在被上下限夹住时。按住不放会以 30 毫秒
			// 的节奏反复撞同一边界，防抖的首沿逻辑仍会每 250 毫秒念一遍，所以这里再做一层。
			if (next == current)
			{
				if (this.SuppressRepeatedWallAnnouncement("bandwidth:" + direction + ":" + next))
				{
					return;
				}
			}
			else
			{
				this._wallAnnounceKey = null;
			}
			this._accessibilityAnnouncer.Announce(text, true);
		}

		/// <summary>
		/// 把任意输入收进 CW 音调的合法值域：负 2000 至负 50、以及 50 至 2000，
		/// 中间的死区直接跳过，并吸附到 CwToneStepHz 的整数倍。
		/// 手动输入 0、负 7、733 这类值都在这里规整，保证听到的、存下的、下次恢复的是同一个数。
		/// </summary>
		private static int NormalizeCwTone(int value)
		{
			if (value > MainForm.CwToneMaximumAbsHz)
			{
				value = MainForm.CwToneMaximumAbsHz;
			}
			else if (value < -MainForm.CwToneMaximumAbsHz)
			{
				value = -MainForm.CwToneMaximumAbsHz;
			}
			int snapped = (int)Math.Round((double)value / (double)MainForm.CwToneStepHz, MidpointRounding.AwayFromZero) * MainForm.CwToneStepHz;
			if (snapped > -MainForm.CwToneMinimumAbsHz && snapped < 0)
			{
				return -MainForm.CwToneMinimumAbsHz;
			}
			if (snapped >= 0 && snapped < MainForm.CwToneMinimumAbsHz)
			{
				return MainForm.CwToneMinimumAbsHz;
			}
			return snapped;
		}

		/// <summary>
		/// CW 音调的播报文本。符号的物理含义是拍频落在上侧还是下侧，
		/// 念负 700 赫读屏听不出方向，所以把符号翻译成边带、数字一律取绝对值。
		/// </summary>
		private static string FormatCwTone(int hertz)
		{
			string side = (hertz < 0) ? "下边带" : "上边带";
			return "音调 " + Math.Abs(hertz) + " 赫，" + side;
		}

		/// <summary>
		/// Ctrl+Shift+加号或减号：CW 音调按 CwToneStepHz 步进。
		/// 跨零点时直接跳到对侧的最小绝对值，否则两端死区会让正负音调互相切不过去。
		/// </summary>
		private void AdjustCwToneForKeyboard(int direction)
		{
			if (this.cwShiftNumericUpDown == null)
			{
				this._accessibilityAnnouncer.Announce("CW 音调不可用", false);
				return;
			}
			if (this._vfo == null || this._vfo.DetectorType != DetectorType.CW)
			{
				this._accessibilityAnnouncer.Announce("CW 音调仅在 CW 等幅报模式下可调", false);
				return;
			}
			int now = Environment.TickCount;
			if (this._cwToneRepeatKey == direction && unchecked(now - this._cwToneRepeatTick) < MainForm.CwToneRepeatGuardMs)
			{
				return;
			}
			this._cwToneRepeatKey = direction;
			this._cwToneRepeatTick = now;
			int current = MainForm.NormalizeCwTone((int)this.cwShiftNumericUpDown.Value);
			int next = current + direction * MainForm.CwToneStepHz;
			if (current >= 0 && next < MainForm.CwToneStepHz)
			{
				// 从上侧越过零点：落到下侧的最小绝对值，而不是卡在正 50。
				next = -MainForm.CwToneMinimumAbsHz;
			}
			else if (current < 0 && next > -MainForm.CwToneStepHz)
			{
				next = MainForm.CwToneMinimumAbsHz;
			}
			next = MainForm.NormalizeCwTone(next);
			bool reachedEdge = (next == current);
			if (!reachedEdge)
			{
				this.CWShift = next;
			}
			string text = MainForm.FormatCwTone(next);
			if (reachedEdge && next > 0)
			{
				text += "，已达最大";
			}
			else if (reachedEdge)
			{
				text += "，已达最小";
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT CWTONE dir=" + direction + " from=" + current + " to=" + next + " edge=" + (reachedEdge ? "1" : "0"));
			}
			// 这条播报不带防抖，顶到边界后按住会每秒念三十多遍，必须在这里拦。
			if (reachedEdge)
			{
				if (this.SuppressRepeatedWallAnnouncement("cwtone:" + direction + ":" + next))
				{
					return;
				}
			}
			else
			{
				this._wallAnnounceKey = null;
			}
			this._accessibilityAnnouncer.Announce(text, false);
		}

		/// <summary>射频增益（单位 0.1 分贝）的口语拼法：「12点5」。F2 状态与增益快捷键共用这一份。</summary>
		private static string FormatGainTenthsDb(int gainTenthsDb)
		{
			return (gainTenthsDb / 10.0).ToString("0.#", CultureInfo.InvariantCulture).Replace(".", "点");
		}

		private void AdjustFrontendGain(int direction)
		{
			IFrontendGainControl gainControl = this._frontendController as IFrontendGainControl;
			if (gainControl == null)
			{
				this._accessibilityAnnouncer.Announce("当前设备不支持增益快捷键", false);
				return;
			}
			int gainTenthsDb;
			string failureReason;
			if (!gainControl.TryAdjustGain(direction, out gainTenthsDb, out failureReason))
			{
				if (string.IsNullOrEmpty(failureReason))
				{
					failureReason = "当前状态不可调";
				}
				this._accessibilityAnnouncer.Announce("射频增益未调整，" + failureReason, false);
				return;
			}
			this.SnapshotCurrentBandFrontendState();
			string gainText = MainForm.FormatGainTenthsDb(gainTenthsDb);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT GAIN dir=" + direction + " gain_db10=" + gainTenthsDb);
			}
			this._accessibilityAnnouncer.AnnounceDelayed("射频增益 " + gainText + " 分贝", MainForm.ShortcutAnnounceDelayMs);
		}

		private void ToggleSpectrumReader()
		{
			if (this._spectrumReaderActive)
			{
				this.ExitSpectrumReader();
				return;
			}
			if (this.spectrumAnalyzer == null || this.spectrumAnalyzer.SpectrumBinCount <= 0)
			{
				this._accessibilityAnnouncer.Announce("频谱数据还没准备好，请稍后再试", false);
				return;
			}
			if (this._waterfallReaderActive)
			{
				this.ExitWaterfallReader(false);
			}
			if (this._signalListActive)
			{
				this.ExitSignalList(false);
			}
			if (this._recordingListActive)
			{
				this.ExitRecordingList(false);
			}
			if (this._favoriteListActive)
			{
				this.ExitFavoriteList(false);
			}
			this._spectrumReaderActive = true;
			long center = this.spectrumAnalyzer.DisplayCenterFrequency;
			if (center <= 0L)
			{
				center = this.vfoFrequencyEdit.Frequency;
			}
			this._spectrumCursorFrequency = this.ClampSpectrumFrequency(center);
			int signalCount = this.CountMergedSignalsAboveNoise();
			// 中心频率只念到千赫（兆赫的 3 位小数）：频谱一格就有几十千赫，末几位小数没有信息量。
			// 只影响这一句播报，_spectrumCursorFrequency 与空格调谐仍用未取整的原值。
			long centerForSpeech = (this._spectrumCursorFrequency + 500L) / 1000L * 1000L;
			string text = "频谱区，中心 " + this._accessibilityAnnouncer.FormatFrequency(centerForSpeech);
			text += signalCount > 0 ? ("，范围内有 " + signalCount + " 个信号") : "，范围内没有明显信号";
			string hint = this.OnceHint("spectrum-entry", "。左右键移动，Home 和 End 到两端，空格调到此处，Ctrl 加 P 列信号，F1 听快捷键，Escape 退出");
			if (hint != null)
			{
				text += hint;
			}
			this._accessibilityAnnouncer.Announce(text, false);
		}

		private void ExitSpectrumReader(bool announce = true)
		{
			if (!this._spectrumReaderActive)
			{
				return;
			}
			this._spectrumReaderActive = false;
			if (announce)
			{
				this._accessibilityAnnouncer.Announce("已退出", false);
			}
		}

		private void ToggleWaterfallReader()
		{
			if (this._waterfallReaderActive)
			{
				this.ExitWaterfallReader();
				return;
			}
			WaterfallSnapshot snapshot;
			string failure;
			if (!this.TryCreateWaterfallSnapshot(out snapshot, out failure))
			{
				this._accessibilityAnnouncer.Announce(failure, false);
				return;
			}
			if (this._spectrumReaderActive)
			{
				this.ExitSpectrumReader(false);
			}
			if (this._signalListActive)
			{
				this.ExitSignalList(false);
			}
			if (this._recordingListActive)
			{
				this.ExitRecordingList(false);
			}
			if (this._favoriteListActive)
			{
				this.ExitFavoriteList(false);
			}
			this._waterfallSnapshot = snapshot;
			this._waterfallReaderActive = true;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("WATERFALL ENTER rows=" + snapshot.RowsAvailable + " columns=" + snapshot.Columns + " center=" + snapshot.DisplayCenterFrequencyHz + " interval=" + snapshot.FrameIntervalMs);
			}
			long center = snapshot.DisplayCenterFrequencyHz;
			if (center <= 0L)
			{
				center = this.vfoFrequencyEdit.Frequency;
			}
			this._waterfallCursorFrequency = this.ClampWaterfallFrequency(center);
			this._waterfallFrameIndex = 0;
			long centerForSpeech = (this._waterfallCursorFrequency + 500L) / 1000L * 1000L;
			string text = "瀑布区，中心频率 " + this._accessibilityAnnouncer.FormatFrequency(centerForSpeech);
			text += "，显示带宽 " + MainForm.FormatBandwidth(snapshot.DisplayedBandwidthHz);
			text += "，当前在最新帧";
			if (this._streamControl == null || !this._streamControl.IsPlaying)
			{
				text += "，接收已停止，正在读取最后快照";
			}
			string hint = this.OnceHint("waterfall-entry", "。左右键选择频率，上下键回看时间，Home 和 End 到频率两端，F5 刷新快照，空格调谐，F1 听快捷键，Escape 退出");
			if (hint != null)
			{
				text += hint;
			}
			this._accessibilityAnnouncer.Announce(text, false);
		}

		private bool TryCreateWaterfallSnapshot(out WaterfallSnapshot snapshot, out string failure)
		{
			snapshot = null;
			if (this.waterfall == null || this.spectrumPanel == null || !this.spectrumPanel.Visible || !this.waterfall.Visible)
			{
				failure = "瀑布图当前未显示，请把视图设为瀑布图或两者";
				return false;
			}
			int frameIntervalMs = (this._waterfallTimer == null) ? 100 : this._waterfallTimer.Interval;
			if (!this.waterfall.TryCreateSnapshot(Math.Max(1, frameIntervalMs), out snapshot))
			{
				failure = "瀑布数据还没准备好，请稍后再试";
				return false;
			}
			if (snapshot.DisplayedBandwidthHz <= 0 || !snapshot.HasMeaningfulData())
			{
				snapshot = null;
				failure = (this._streamControl != null && this._streamControl.IsPlaying) ? "瀑布空白，设备可能无信号" : "瀑布暂无数据，请先开始接收";
				return false;
			}
			failure = null;
			return true;
		}

		private void ExitWaterfallReader(bool announce = true)
		{
			if (!this._waterfallReaderActive)
			{
				return;
			}
			this._waterfallReaderActive = false;
			this._waterfallSnapshot = null;
			this._waterfallFrameIndex = 0;
			if (announce)
			{
				this._accessibilityAnnouncer.Announce("已退出", false);
			}
		}

		private void RefreshWaterfallSnapshot()
		{
			if (!this._waterfallReaderActive)
			{
				return;
			}
			WaterfallSnapshot refreshed;
			string failure;
			if (!this.TryCreateWaterfallSnapshot(out refreshed, out failure))
			{
				this._accessibilityAnnouncer.Announce("瀑布快照刷新失败，" + failure, false);
				return;
			}
			this._waterfallSnapshot = refreshed;
			this._waterfallCursorFrequency = this.ClampWaterfallFrequency(this._waterfallCursorFrequency);
			if (this._waterfallFrameIndex >= refreshed.RowsAvailable)
			{
				this._waterfallFrameIndex = refreshed.RowsAvailable - 1;
			}
			string text = "瀑布快照已刷新，有效 " + refreshed.RowsAvailable + " 帧";
			text += "，约 " + MainForm.FormatWaterfallDuration(refreshed.GetApproximateDurationSeconds());
			this._accessibilityAnnouncer.Announce(text, false);
		}

		private void MoveWaterfallCursor(int direction)
		{
			if (!this._waterfallReaderActive || this._waterfallSnapshot == null)
			{
				return;
			}
			long step = (long)this.waterfall.StepSize;
			if (step <= 0L)
			{
				step = 1000L;
			}
			this._waterfallCursorFrequency = this.ClampWaterfallFrequency(this._waterfallCursorFrequency + (long)direction * step);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("WATERFALL MOVE dir=" + direction + " step=" + step + " freq=" + this._waterfallCursorFrequency + " frame=" + this._waterfallFrameIndex);
			}
			this.AnnounceWaterfallCursor(MainForm.WaterfallKeyDelayMs);
		}

		private void JumpWaterfallEdge(bool toRight)
		{
			if (!this._waterfallReaderActive || this._waterfallSnapshot == null)
			{
				return;
			}
			this._waterfallCursorFrequency = toRight ? this._waterfallSnapshot.RightFrequencyHz : this._waterfallSnapshot.LeftFrequencyHz;
			this.AnnounceWaterfallCursor(0);
		}

		private long ClampWaterfallFrequency(long frequency)
		{
			if (this._waterfallSnapshot == null)
			{
				return frequency;
			}
			if (frequency < this._waterfallSnapshot.LeftFrequencyHz)
			{
				return this._waterfallSnapshot.LeftFrequencyHz;
			}
			if (frequency > this._waterfallSnapshot.RightFrequencyHz)
			{
				return this._waterfallSnapshot.RightFrequencyHz;
			}
			return frequency;
		}

		private void MoveWaterfallFrame(int direction)
		{
			if (!this._waterfallReaderActive || this._waterfallSnapshot == null)
			{
				return;
			}
			int next = this._waterfallFrameIndex + direction;
			if (next < 0)
			{
				this._accessibilityAnnouncer.Announce("已是最新帧", false);
				return;
			}
			if (next >= this._waterfallSnapshot.RowsAvailable)
			{
				this._accessibilityAnnouncer.Announce("已到最早帧", false);
				return;
			}
			this._waterfallFrameIndex = next;
			this.AnnounceWaterfallFrame();
		}

		private void AnnounceWaterfallCursor(int delayMs)
		{
			if (!this._waterfallReaderActive || this._waterfallSnapshot == null)
			{
				return;
			}
			string text = this._accessibilityAnnouncer.FormatFrequency(this._waterfallCursorFrequency);
			if (this._waterfallFrameIndex > 0)
			{
				text += "，第 " + (this._waterfallFrameIndex + 1) + " 帧";
				string age = this.FormatWaterfallAge(this._waterfallFrameIndex);
				if (age != null)
				{
					text += "，" + age;
				}
			}
			string trend = this.DescribeWaterfallTrend(this._waterfallSnapshot.FindColumn(this._waterfallCursorFrequency));
			if (trend != null)
			{
				text += "，" + trend;
			}
			if (delayMs > 0)
			{
				this._accessibilityAnnouncer.AnnounceDelayed(text, delayMs);
			}
			else
			{
				this._accessibilityAnnouncer.Announce(text, false);
			}
		}

		private void AnnounceWaterfallFrame()
		{
			if (!this._waterfallReaderActive || this._waterfallSnapshot == null)
			{
				return;
			}
			string text = "第 " + (this._waterfallFrameIndex + 1) + " 帧";
			if (this._waterfallFrameIndex == 0)
			{
				text += "，最新";
			}
			else
			{
				string age = this.FormatWaterfallAge(this._waterfallFrameIndex);
				if (age != null)
				{
					text += "，" + age;
				}
			}
			text += "，" + this._accessibilityAnnouncer.FormatFrequency(this._waterfallCursorFrequency);
			string trend = this.DescribeWaterfallTrend(this._waterfallSnapshot.FindColumn(this._waterfallCursorFrequency));
			if (trend != null)
			{
				text += "，" + trend;
			}
			this._accessibilityAnnouncer.AnnounceDelayed(text, MainForm.WaterfallKeyDelayMs);
		}

		private string DescribeWaterfallTrend(int column)
		{
			if (this._waterfallSnapshot == null)
			{
				return null;
			}
			int remaining = this._waterfallSnapshot.RowsAvailable - this._waterfallFrameIndex;
			int count = Math.Min(MainForm.WaterfallTrendFrames, remaining);
			if (count < 4)
			{
				return "变化数据不足";
			}
			int middle = count / 2;
			double newerTotal = 0.0;
			int newerCount = 0;
			for (int i = 0; i < middle; i++)
			{
				int index = this._waterfallSnapshot.GetIntensityIndex(this._waterfallFrameIndex + i, column);
				if (index >= 0)
				{
					newerTotal += index;
					newerCount++;
				}
			}
			double olderTotal = 0.0;
			int olderCount = 0;
			for (int i = middle; i < count; i++)
			{
				int index = this._waterfallSnapshot.GetIntensityIndex(this._waterfallFrameIndex + i, column);
				if (index >= 0)
				{
					olderTotal += index;
					olderCount++;
				}
			}
			if (newerCount == 0 || olderCount == 0)
			{
				return "变化数据不足";
			}
			double difference = newerTotal / (double)newerCount - olderTotal / (double)olderCount;
			if (difference >= (double)MainForm.WaterfallTrendDeadband)
			{
				return "最近 " + count + " 帧变亮";
			}
			if (difference <= (double)(-MainForm.WaterfallTrendDeadband))
			{
				return "最近 " + count + " 帧变暗";
			}
			return "最近 " + count + " 帧稳定";
		}

		private string FormatWaterfallAge(int frameIndex)
		{
			if (this._waterfallSnapshot == null || frameIndex <= 0)
			{
				return null;
			}
			double seconds = this._waterfallSnapshot.GetApproximateAgeSeconds(frameIndex);
			if (seconds < 0.95)
			{
				return null;
			}
			if (seconds < 10.0)
			{
				return "约 " + seconds.ToString("0.0", CultureInfo.InvariantCulture).Replace(".", "点") + " 秒前";
			}
			return "约 " + Math.Round(seconds).ToString(CultureInfo.InvariantCulture) + " 秒前";
		}

		private static string FormatWaterfallDuration(double seconds)
		{
			if (seconds < 10.0)
			{
				return seconds.ToString("0.0", CultureInfo.InvariantCulture).Replace(".", "点") + " 秒";
			}
			return Math.Round(seconds).ToString(CultureInfo.InvariantCulture) + " 秒";
		}

		private void TuneToWaterfallCursor()
		{
			long frequency = this._waterfallCursorFrequency;
			this.vfoFrequencyEdit.Frequency = frequency;
			if (this.vfoFrequencyEdit.Frequency != frequency)
			{
				this._accessibilityAnnouncer.Announce("这个频率超出了设备可调范围", false);
				return;
			}
			this._accessibilityAnnouncer.Announce("已调到 " + this._accessibilityAnnouncer.FormatFrequency(frequency) + this.DescribeSamplingSwitchHint(), false);
		}

		private void MoveSpectrumCursor(int direction)
		{
			long step = (long)this.spectrumAnalyzer.StepSize;
			if (step <= 0L)
			{
				step = 1000L;
			}
			this._spectrumCursorFrequency = this.ClampSpectrumFrequency(this._spectrumCursorFrequency + (long)direction * step);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("MOVE dir=" + direction + " step=" + step + " freq=" + this._spectrumCursorFrequency);
			}
			this.AnnounceSpectrumCursor(MainForm.SpectrumKeyDelayMs);
		}

		private void JumpSpectrumEdge(bool toRight)
		{
			int bins = this.spectrumAnalyzer.SpectrumBinCount;
			if (bins <= 0)
			{
				return;
			}
			this._spectrumCursorFrequency = this.spectrumAnalyzer.GetFrequencyAtBin(toRight ? (bins - 1) : 0);
			this.AnnounceSpectrumCursor(0);
		}

		private long ClampSpectrumFrequency(long frequency)
		{
			int bins = this.spectrumAnalyzer.SpectrumBinCount;
			if (bins <= 0)
			{
				return frequency;
			}
			long left = this.spectrumAnalyzer.GetFrequencyAtBin(0);
			long right = this.spectrumAnalyzer.GetFrequencyAtBin(bins - 1);
			if (frequency < left)
			{
				return left;
			}
			if (frequency > right)
			{
				return right;
			}
			return frequency;
		}

		private void AnnounceSpectrumCursor(int delayMs)
		{
			int bins = this.spectrumAnalyzer.SpectrumBinCount;
			if (bins <= 0)
			{
				this._accessibilityAnnouncer.Announce("频谱数据还没准备好", false);
				return;
			}
			long left = this.spectrumAnalyzer.GetFrequencyAtBin(0);
			long bandwidth = (long)this.spectrumAnalyzer.DisplayedBandwidth;
			int bin = 0;
			if (bandwidth > 0L)
			{
				bin = (int)((this._spectrumCursorFrequency - left) * (long)bins / bandwidth);
			}
			if (bin < 0)
			{
				bin = 0;
			}
			if (bin >= bins)
			{
				bin = bins - 1;
			}
			string text = this._accessibilityAnnouncer.FormatFrequency(this._spectrumCursorFrequency);
			float level = this.spectrumAnalyzer.GetLevelInDb(bin);
			if (!float.IsNaN(level))
			{
				string verdict = this.DescribeLevel(level);
				// 判语与分贝交给共用拼法：只说一个相对量，别在这里再拼一遍「读数」。
				string reading = MainForm.DescribeLevelReading(verdict, level, this.spectrumAnalyzer.GetNoiseFloorInDb(), false);
				if (!string.IsNullOrEmpty(reading))
				{
					text += "，" + reading;
				}
			}
			if (delayMs > 0)
			{
				// 方向键：延后送出，避开读屏软件对方向键的即时处理把语音掐断。
				this._accessibilityAnnouncer.AnnounceDelayed(text, delayMs);
			}
			else
			{
				this._accessibilityAnnouncer.Announce(text, false);
			}
		}

		private void AnnounceStrongestPeak()
		{
			int bins = this.spectrumAnalyzer.SpectrumBinCount;
			if (bins <= 0)
			{
				this._accessibilityAnnouncer.Announce("频谱数据还没准备好", false);
				return;
			}
			long[] mergedFrequencies;
			float[] mergedLevels;
			// 与 F8 信号列表共用同一份合并口径：控件自带的合并宽度只有 4 个点位，
			// 会把一个 200 千赫宽的 WFM 台算成七八个，列出来的数字对不上。
			if (!this.CollectSignalsAboveNoise(out mergedFrequencies, out mergedLevels) || mergedFrequencies.Length == 0)
			{
				// 区分"真的没电台"和"设备根本没在输出"，两种情况处理方式完全不同。
				float span = this.spectrumAnalyzer.GetSpectrumSpanInDb();
				if (!float.IsNaN(span) && span < 2f)
				{
					this._accessibilityAnnouncer.Announce("频谱空白，设备无信号", false);
				}
				else
				{
					this._accessibilityAnnouncer.Announce("没有明显信号", false);
				}
				return;
			}
			int count = mergedFrequencies.Length;
			// 只念频率。这里列出的都已经过门限，再补"强信号 / 分贝"是重复信息，
			// 具体强度留给左右键逐点去听，列信号只回答"有没有、在哪"。
			string text = count > 9 ? "9 个以上信号，最强 " : (count + " 个信号，最强 ");
			text += this._accessibilityAnnouncer.FormatFrequency(mergedFrequencies[0]);
			if (count > 1)
			{
				text += "，其次 " + this._accessibilityAnnouncer.FormatFrequency(mergedFrequencies[1]);
			}
			this._spectrumCursorFrequency = this.ClampSpectrumFrequency(mergedFrequencies[0]);
			this._accessibilityAnnouncer.Announce(text, false);
		}

		private void TuneToSpectrumCursor()
		{
			long frequency = this._spectrumCursorFrequency;
			this.vfoFrequencyEdit.Frequency = frequency;
			if (this.vfoFrequencyEdit.Frequency != frequency)
			{
				this._accessibilityAnnouncer.Announce("这个频率超出了设备可调范围", false);
				return;
			}
			this._accessibilityAnnouncer.Announce("已调到 " + this._accessibilityAnnouncer.FormatFrequency(frequency) + this.DescribeSamplingSwitchHint(), false);
		}

		/// <summary>按当前底噪判断该点位是底噪还是有信号，返回朗读用的短词。数据无效返回 null。</summary>
		private string DescribeLevel(float levelDb)
		{
			if (float.IsNaN(levelDb) || this.spectrumAnalyzer == null)
			{
				return null;
			}
			float noiseDb = this.spectrumAnalyzer.GetNoiseFloorInDb();
			if (float.IsNaN(noiseDb))
			{
				return null;
			}
			return this.DescribeDeltaLevel(levelDb - noiseDb);
		}

		/// <summary>
		/// 扫描/巡听用的分级：传进来的已经是「高于底噪多少」，不能再减一次当下的底噪。
		/// 那是另一帧的数，减了会算出比整屏极差还大的差值（实测 24.9 对 13.1）。
		/// 与 DescribeLevel 的唯一区别就是这里不做任何现读。
		/// </summary>
		private string DescribeDeltaLevel(float deltaDb)
		{
			if (float.IsNaN(deltaDb))
			{
				return null;
			}
			if (deltaDb >= MainForm.StrongSignalDb)
			{
				return MainForm.SignalMeterStrongVerdict;
			}
			if (deltaDb >= MainForm.WeakSignalDb)
			{
				return MainForm.SignalMeterPlainVerdict;
			}
			return MainForm.SignalMeterQuietVerdict;
		}

		/// <summary>
		/// 判语加一个分贝数。四处共用：频谱光标、F2 状态、信号监视、信号列表。
		/// 之前每处各自拼成「信号，读数 12 分贝，高出底噪 15 分贝」——判语和两个数说的是同一件事，
		/// 听众既分不清哪个是哪个，也不知道「读数」是绝对 dBFS、会随增益漂移、跨设备不可比。
		/// 现在只留一条信息链：「底噪」说完结论就走（差值只是噪声涨落）；
		/// 「信号」这个判语省掉（既然在念分贝就说明有信号），「强信号」留着，那是分级；
		/// 分贝只念「高出底噪」，底噪值不可用时才退回「读数」。
		/// keepPlainVerdict 供「出现信号」这类转折句用：那里「信号」是谓语，省了句子就不完整。
		/// includeDecibels 供信号监视这种自动播报关掉分贝：数值交给 F2 现查，自动播报只报判语与转折。
		/// </summary>
		private static string DescribeLevelReading(string verdict, float levelDb, float noiseDb, bool keepPlainVerdict, bool includeDecibels = true)
		{
			if (verdict == MainForm.SignalMeterQuietVerdict)
			{
				return verdict;
			}
			StringBuilder stringBuilder = new StringBuilder();
			if (verdict != null && (keepPlainVerdict || verdict != MainForm.SignalMeterPlainVerdict || !includeDecibels))
			{
				stringBuilder.Append(verdict);
			}
			if (includeDecibels)
			{
				string decibels = null;
				if (!float.IsNaN(noiseDb) && levelDb - noiseDb > 0f)
				{
					decibels = "高出底噪 " + MainForm.FormatDecibels(levelDb - noiseDb);
				}
				else if (!float.IsNaN(levelDb))
				{
					decibels = "读数 " + MainForm.FormatDecibels(levelDb);
				}
				if (decibels != null)
				{
					if (stringBuilder.Length > 0)
					{
						stringBuilder.Append('，');
					}
					stringBuilder.Append(decibels);
				}
			}
			return stringBuilder.ToString();
		}

		/// <summary>
		/// 一条统一的“当前状态”文本：波段，频率，解调模式，带宽，该模式的关键参数。
		/// 波段跳转和快捷键切模式都走这一份，保证念出来的顺序、内容永远一致，
		/// 也保证念的每一项都确实是刚刚应用过的那一份参数。
		/// </summary>
		private string BuildBandModeStateText()
		{
			StringBuilder stringBuilder = new StringBuilder();
			if (this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length
				&& this.FrequencyBelongsToActiveBand())
			{
				stringBuilder.Append(MainForm._bandPresets[this._activeBandIndex].Name).Append('，');
			}
			else if (this.FrequencyOutsideAllBands(this.Frequency))
			{
				// 频率已经跑出所有预置波段（例如 6.9 兆赫），再念旧波段名就是假信息。
				stringBuilder.Append(MainForm.OutsideAnyBandText).Append('，');
			}
			stringBuilder.Append(MainForm.FormatFrequencyForBand(this.Frequency));
			stringBuilder.Append('，').Append(this.DescribeDemodulator());
			stringBuilder.Append("，带宽 ").Append(MainForm.FormatBandwidth(this.FilterBandwidth));
			string extra = this.DescribeModeKeyParameters();
			if (!string.IsNullOrEmpty(extra))
			{
				stringBuilder.Append('，').Append(extra);
			}
			return stringBuilder.ToString();
		}

		private string BuildModeSwitchText(bool changed)
		{
			// “无需切换”四个字要说出来：盲人只听到“当前已是 WFM”时，分不清是
			// 按键没生效，还是本来就在这个模式上。
			string lead = changed ? "已切换到 " : "无需切换，当前已是 ";
			if (this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				return lead + this.BuildBandModeStateText();
			}
			string name = this.DescribeDemodulator();
			if (string.IsNullOrEmpty(name))
			{
				name = "解调模式";
			}
			return lead + name + "，" + this.BuildBandModeStateText();
		}

		/// <summary>
		/// 按模式挑最有辨识度的参数：WFM 说立体声，NFM/AM 说静噪，CW 说音调。
		/// 其余模式带宽本身就够区分，不额外制造噪音。
		/// </summary>
		private string DescribeModeKeyParameters()
		{
			if (this._vfo == null)
			{
				return null;
			}
			switch (this._vfo.DetectorType)
			{
			case DetectorType.WFM:
				return "立体声 " + (this.fmStereoCheckBox.Checked ? "开" : "关");
			case DetectorType.NFM:
			case DetectorType.AM:
			{
				string text;
				if (!this.SquelchEnabled)
				{
					text = "静噪 关";
				}
				else
				{
					// 只报 0 到 100 的刻度值，和 Ctrl+Shift+F3/F4 改阈值时的念法一致。
					// 以前 AM 额外拼「约负 X 分贝」（刻度减 150，对应 AmDetector 内部的
					// 20log10(包络) 门限），但那个刻度和频谱里播报的 dBFS（底噪、高出底噪）
					// 不是同一把尺子，同一句话里并排念只会误导；换算关系保留在快捷键表。
					text = "静噪 开，阈值 " + this.SquelchThreshold;
				}
				if (this._vfo.DetectorType == DetectorType.AM)
				{
					if (this.lockCarrierCheckBox.Checked)
					{
						text += "，同步检波";
						// 抗衰落只在同步检波开着时才真正生效（Vfo 里的条件是
						// _lockCarrier && _useAntiFading，还要已锁定）。同步检波关着
						// 还念“抗衰落”，用户会以为它在压衰落，实际一点没起作用——
						// 航空通信存下来的参数正好是同步检波关、抗衰落开。
						if (this.useAntiFadingCheckBox.Checked)
						{
							text += "，抗衰落";
						}
					}
				}
				return text;
			}
			case DetectorType.CW:
				return MainForm.FormatCwTone(this.CWShift);
			default:
				return null;
			}
		}

		/// <summary>
		/// Ctrl+F2：把当前波段、当前解调模式自己的全部 19 项逐项念一遍。
		/// 数据取自这个"波段 × 模式"格子里存的那一份，念之前先把屏幕实时值同步进去，
		/// 所以听到的就是下次进这个波段会恢复的值。
		/// </summary>
		private void AnnounceBandModeStateDetail()
		{
			this.SaveCurrentBandState();
			int[] state;
			string band;
			if (this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length && this._vfo != null)
			{
				band = MainForm._bandPresets[this._activeBandIndex].Name;
				state = this.GetBandModeState(this._activeBandIndex, this._vfo.DetectorType);
			}
			else
			{
				band = "未进入任何波段";
				state = this.GetModeState();
			}
			if (this.FrequencyOutsideAllBands(this.Frequency))
			{
				// 参数仍旧读活动波段那一格（下次进它就是这套），但不能说「本波段」。
				band = MainForm.OutsideAnyBandText;
			}
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append(band).Append("，").Append(this.DescribeDemodulator())
				.Append("，本波段本模式独立参数，带宽 ").Append(MainForm.FormatBandwidth(state[0]));
			stringBuilder.Append("，滤波器 ").Append(this.DescribeFilterTypeName(state[2]))
				.Append(' ').Append(state[1]).Append(" 阶");
			stringBuilder.Append("，静噪 ").Append(state[4] == 1 ? ("开，阈值 " + state[3]) : "关");
			if (state[9] == 1)
			{
				stringBuilder.Append("，AGC 开，阈值 ").Append(state[14]).Append(" 分贝，衰减 ").Append(state[15]).Append("，斜率 ").Append(state[16]);
				stringBuilder.Append(state[17] == 1 ? "，挂起开" : "，挂起关");
			}
			else
			{
				stringBuilder.Append("，AGC 关");
			}
			stringBuilder.Append("，对齐网格 ").Append(state[6] == 1 ? "开" : "关");
			stringBuilder.Append("，步进 ").Append(this.DescribeStepSizeByIndex(state[7]));
			stringBuilder.Append("，单增益 ").Append(state[8] == 1 ? "开" : "关");
			stringBuilder.Append("，同步检波 ").Append(state[10] == 1 ? "开" : "关");
			// 抗衰落要点是“有没有生效”：同步检波关着时这个开关虽然存的是开，
			// 实际不参与解调，念成“开”会让人以为衰落已经被压住了。
			if (state[11] != 1)
			{
				stringBuilder.Append("，抗衰落 关");
			}
			else if (state[10] == 1)
			{
				stringBuilder.Append("，抗衰落 开");
			}
			else
			{
				stringBuilder.Append("，抗衰落 开，但同步检波关，未生效");
			}
			stringBuilder.Append("，立体声 ").Append(state[12] == 1 ? "开" : "关");
			stringBuilder.Append("，音频滤波 ").Append(state[13] == 1 ? "开" : "关");
			if (this._vfo != null && this._vfo.DetectorType == DetectorType.CW)
			{
				stringBuilder.Append("，").Append(MainForm.FormatCwTone(state[5]));
			}
			// 频偏也是这一格的一部分，不念出来就等于"完整参数"缺了一项。
			// 旧快照没有第 19 项时退回当前实际在用的值，不念一个假的 0。
			int detailPpm = (state.Length > 18) ? state[18] : this._ppmCorrection;
			stringBuilder.Append("，频率校正 ").Append((detailPpm == 0) ? "0，未启用" : (MainForm.FormatPpmNumber(detailPpm) + " ppm"));
			this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
		}

		private string DescribeFilterTypeName(int index)
		{
			if (this.filterTypeComboBox != null && index >= 0 && index < this.filterTypeComboBox.Items.Count)
			{
				return this.filterTypeComboBox.Items[index].ToString();
			}
			return "类型 " + index;
		}

		private string DescribeStepSizeByIndex(int index)
		{
			if (this.stepSizeComboBox != null && index >= 0 && index < this.stepSizeComboBox.Items.Count)
			{
				return this.stepSizeComboBox.Items[index].ToString();
			}
			return (this.stepSizeComboBox == null) ? "未知" : this.stepSizeComboBox.Text;
		}

		/// <summary>
		/// F2：把当前关键设置合成一句。盲人看不到界面，改过几项之后没法"扫一眼"确认，
		/// 只能靠这个随时把状态读出来。只念状态，不念操作方法（操作方法在 F1）。
		/// </summary>
		private void AnnounceStatusSummary()
		{
			// 朗读必须和存储是同一份数：先把屏幕上的实时值写回本波段本模式的格子，
			// 再按同一份数据念；否则听到的和下次进这个波段恢复的会是两套值。
			this.SaveCurrentBandState();
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append(this._accessibilityAnnouncer.FormatFrequencyFine(this.vfoFrequencyEdit.Frequency));
			long statusFrequency = this.vfoFrequencyEdit.Frequency;
			if (this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length
				&& this.FrequencyBelongsToActiveBand(statusFrequency))
			{
				stringBuilder.Append('，').Append(MainForm._bandPresets[this._activeBandIndex].Name);
			}
			else if (this.FrequencyOutsideAllBands(statusFrequency))
			{
				stringBuilder.Append('，').Append(MainForm.OutsideAnyBandText);
			}
			string demodulator = this.DescribeDemodulator();
			if (demodulator != null)
			{
				stringBuilder.Append("，").Append(demodulator);
			}
			int bandwidth = (this._vfo != null) ? this._vfo.Bandwidth : (int)this.filterBandwidthNumericUpDown.Value;
			stringBuilder.Append("，带宽 ").Append(MainForm.FormatBandwidth(bandwidth));
			if (this._statusDetailBrief)
			{
				// 简版到此为止：只念频率、波段、模式、带宽。停止和静音比参数更要紧，
				// 这两个状态照旧补在末尾，不因为选了简版就听不出来没声音。
				bool briefPlaying = this._streamControl != null && this._streamControl.IsPlaying;
				if (!briefPlaying)
				{
					stringBuilder.Append("，已停止");
				}
				else if (this._vfo != null && this._vfo.Muted)
				{
					stringBuilder.Append("，已静音");
				}
				this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
				return;
			}
			string modeKeyParameters = this.DescribeModeKeyParameters();
			if (!string.IsNullOrEmpty(modeKeyParameters))
			{
				stringBuilder.Append("，").Append(modeKeyParameters);
			}
			string samplingMode = this.DescribeSamplingMode();
			if (samplingMode != null)
			{
				stringBuilder.Append("，").Append(samplingMode);
			}
			string frontendGain = this.DescribeFrontendGainForStatus();
			if (frontendGain != null)
			{
				stringBuilder.Append("，").Append(frontendGain);
			}
			bool playing = this._streamControl != null && this._streamControl.IsPlaying;
			if (!playing)
			{
				// 停止状态只说到「已停止」为止：信号强度、采样率、FFT、静噪都是流在跑才有意义的东西，
				// 停下来还念一遍只是噪音。之前这里会拼成「已停止，信号 状态未知，接收已停止」。
				stringBuilder.Append("，已停止");
				this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
				return;
			}
			if (this._vfo != null && this._vfo.Muted)
			{
				// 静音时用户只需要知道当前被静音；信号、采样率、FFT 等细节没有实际收听意义。
				stringBuilder.Append("，已静音");
				this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
				return;
			}
			string rds = this.DescribeRdsMetadata();
			if (rds != null)
			{
				stringBuilder.Append("，").Append(rds);
			}
			string signalStatus = this.DescribeCurrentSignalStatus();
			// 底噪绝对电平（dBFS，与显示上限同一条刻度）：调射频增益时最直接的对照。
			// 底噪离显示上限不足几分贝就是增益开过头，跟着「高出底噪 X 分贝」一起听，
			// 才知道这个 X 是在多高的底噪上量出来的。
			float noiseFloorDb = (this.spectrumAnalyzer != null) ? this.spectrumAnalyzer.GetNoiseFloorInDb() : float.NaN;
			if (signalStatus == MainForm.SignalMeterQuietVerdict && !float.IsNaN(noiseFloorDb))
			{
				// 这一格本来就在底噪上：状态词就是一个「底噪」，再拼「，底噪 X 分贝」
				// 会念成「底噪，底噪 负38 分贝」（2026-12-24 22:28 日志实测）。合并成一句。
				stringBuilder.Append("，底噪 ").Append(MainForm.FormatDecibels(noiseFloorDb));
			}
			else
			{
				stringBuilder.Append("，").Append(signalStatus);
				if (!float.IsNaN(noiseFloorDb))
				{
					stringBuilder.Append("，底噪 ").Append(MainForm.FormatDecibels(noiseFloorDb));
				}
			}
			double sampleRate = this.GetInputSampleRateForStatus();
			if (sampleRate > 0.0)
			{
				stringBuilder.Append("，采样率 ").Append(MainForm.FormatSampleRateSummary(sampleRate));
			}
			stringBuilder.Append("，调谐方式 ").Append(this.DescribeTuningStyle());
			this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
		}

		/// <summary>
		/// Ctrl+Shift+1：在详版和简版之间切换 F2 状态播报。
		/// 详版念全部；简版只念频率、波段、模式、带宽，外带停止和静音两个要紧状态。
		/// 写进配置，重启后保留；Ctrl+Shift+F2 的完整参数永远是全量，不受这一档影响。
		/// </summary>
		private void ToggleStatusDetailForKeyboard()
		{
			this._statusDetailBrief = !this._statusDetailBrief;
			bool persistFailed = false;
			try
			{
				Utils.SaveSetting(MainForm.StatusDetailSettingKey, this._statusDetailBrief ? "brief" : "full");
			}
			catch (Exception ex)
			{
				persistFailed = true;
				this._accessibilityAnnouncer.Diag("STATUS DETAIL save failed " + ex.GetType().Name + ": " + ex.Message);
			}
			string text = this._statusDetailBrief
				? "状态播报简版，只念频率、波段、模式、带宽"
				: "状态播报详版，念全部参数";
			if (persistFailed)
			{
				text += "，这个设置没能存下来，重启会还原";
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT STATUS DETAIL brief=" + (this._statusDetailBrief ? "1" : "0"));
			}
			this._accessibilityAnnouncer.Announce(text, false);
		}

		/// <summary>
		/// Ctrl+Shift+7 / 8：扫描门限减一 / 加一。门限就是「高出底噪多少分贝算有信号」，
		/// 扫描、信号列表、巡听、电平分级、信号监视共用这一个数，改完立刻生效不用重启。
		/// 减小更灵敏、更容易收到弱台也更容易把杂散当信号；增大更严格、只留强台。
		/// 同时写回 A11y.WeakSignalDb 与 A11y.StrongSignalDb，下次启动还是这一对值。
		/// </summary>
		private void AdjustScanThresholdForKeyboard(int direction)
		{
			int current = (int)MainForm.WeakSignalDb;
			int next = current + direction;
			if (next < MainForm.WeakSignalDbMin)
			{
				next = MainForm.WeakSignalDbMin;
			}
			if (next > MainForm.WeakSignalDbMax)
			{
				next = MainForm.WeakSignalDbMax;
			}
			bool atWall = (next == current);
			bool persistFailed = false;
			if (!atWall)
			{
				MainForm.WeakSignalDb = (float)next;
				MainForm.StrongSignalDb = (float)(next + MainForm.StrongSignalDbGap);
				try
				{
					Utils.SaveSetting("A11y.WeakSignalDb", next);
					Utils.SaveSetting("A11y.StrongSignalDb", next + MainForm.StrongSignalDbGap);
				}
				catch (Exception ex)
				{
					persistFailed = true;
					this._accessibilityAnnouncer.Diag("THRESHOLD save failed " + ex.GetType().Name + ": " + ex.Message);
				}
			}
			string text = "扫描门限 " + next + " 分贝";
			if (atWall)
			{
				text += (next >= MainForm.WeakSignalDbMax) ? "，已达最高" : "，已达最低";
			}
			else
			{
				text += (direction < 0) ? "，更灵敏" : "，更严格";
				string hint = this.OnceHint("scan-threshold", "。高出底噪多少分贝算有信号，扫描和信号列表都按它判");
				if (hint != null)
				{
					text += hint;
				}
			}
			if (persistFailed)
			{
				text += "，这个设置没能存下来，重启会还原";
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT THRESHOLD weak=" + next + " strong=" + (next + MainForm.StrongSignalDbGap) + " dir=" + direction + " wall=" + (atWall ? "1" : "0"));
			}
			if (atWall)
			{
				string wallKey = "threshold:" + direction;
				bool repeated = (this._thresholdWallKey == wallKey)
					&& ((DateTime.Now - this._thresholdWallAt).TotalMilliseconds < (double)MainForm.ThresholdWallRepeatMs);
				this._thresholdWallKey = wallKey;
				this._thresholdWallAt = DateTime.Now;
				if (repeated)
				{
					return;
				}
			}
			else
			{
				this._thresholdWallKey = null;
			}
			this._accessibilityAnnouncer.Announce(text, true);
		}

		/// <summary>
		/// WFM 的 RDS 电台名与 RadioText。只在信息有效时返回文本；
		/// 无 RDS、非 WFM 或数据尚未同步时保持 F2 原样，不额外制造噪音。
		/// </summary>
		private string DescribeRdsMetadata()
		{
			if (this._vfo == null || this._vfo.DetectorType != DetectorType.WFM)
			{
				return null;
			}
			string stationName = MainForm.NormalizeRdsText(this._vfo.RdsStationName);
			string stationText = MainForm.NormalizeRdsText(this._vfo.RdsStationText);
			if (string.IsNullOrEmpty(stationName) && string.IsNullOrEmpty(stationText))
			{
				return null;
			}
			StringBuilder stringBuilder = new StringBuilder();
			if (!string.IsNullOrEmpty(stationName))
			{
				stringBuilder.Append("电台 ").Append(stationName);
			}
			if (!string.IsNullOrEmpty(stationText) && !string.Equals(stationText, stationName, StringComparison.OrdinalIgnoreCase))
			{
				if (stringBuilder.Length > 0)
				{
					stringBuilder.Append("，");
				}
				stringBuilder.Append("RDS 文本 ").Append(stationText);
			}
			return stringBuilder.ToString();
		}

		/// <summary>
		/// RDS 的 8 字符电台名常带填充空格，RadioText 也可能含连续控制字符。
		/// 播报前统一压成一个空格并去掉首尾空白。
		/// </summary>
		private static string NormalizeRdsText(string text)
		{
			if (string.IsNullOrEmpty(text))
			{
				return null;
			}
			StringBuilder stringBuilder = new StringBuilder(text.Length);
			bool pendingSpace = false;
			for (int i = 0; i < text.Length; i++)
			{
				char c = text[i];
				if (char.IsWhiteSpace(c) || char.IsControl(c))
				{
					pendingSpace = stringBuilder.Length > 0;
					continue;
				}
				if (pendingSpace)
				{
					stringBuilder.Append(' ');
					pendingSpace = false;
				}
				stringBuilder.Append(c);
			}
			return stringBuilder.Length > 0 ? stringBuilder.ToString() : null;
		}

		private string DescribeCurrentSignalStatus()
		{
			// 取数这段与 F3 信号监视同一条路（TryReadTunedSignalLevel）：以前这里整段复制了一份，
			// 两处各改各的迟早分家；现在只保留一句文案差别（F2 历来简写「不在显示范围内」）。
			float level;
			string reason;
			if (!this.TryReadTunedSignalLevel(out level, out reason))
			{
				return (reason == "当前频率不在显示范围内") ? "不在显示范围内" : reason;
			}
			string verdict = this.DescribeLevel(level);
			if (verdict == null)
			{
				return "读数无效";
			}
			// 判语与分贝的统一拼法在 DescribeLevelReading：只念一个「高出底噪」，
			// 不再把绝对读数和相对量并排念出去。
			string text = MainForm.DescribeLevelReading(verdict, level, this.spectrumAnalyzer.GetNoiseFloorInDb(), false);
			// 电平顶到显示上限（与扫描的饱和判据同一条线：DisplayOffset 减 0.2 分贝）：
			// 多半是射频增益开过头，整条包络被抬到撞顶。只在撞顶时补这半句，正常读数一个字不变。
			if (level >= (float)this.spectrumAnalyzer.DisplayOffset - 0.2f)
			{
				text += "，顶到显示上限，可能饱和，可调低射频增益";
			}
			return text;
		}

		private double GetInputSampleRateForStatus()
		{
			if (this._streamControl != null && this._streamControl.SampleRate > 0.0)
			{
				return this._streamControl.SampleRate;
			}
			IIQStreamController iqStreamController = this._frontendController as IIQStreamController;
			if (iqStreamController != null && iqStreamController.Samplerate > 0.0)
			{
				return iqStreamController.Samplerate;
			}
			if (this.SourceIsSoundCard && this.sampleRateComboBox != null)
			{
				return MainForm.ParseSampleRate(this.sampleRateComboBox.Text);
			}
			return 0.0;
		}

		private string DescribeTuningStyle()
		{
			switch (this._tuningStyle)
			{
				case TuningStyle.Free:
					return "自由调谐";
				case TuningStyle.Sticky:
					return "粘滞调谐";
				case TuningStyle.Center:
					return "居中调谐";
				default:
					return "未知";
			}
		}

		private static string FormatSampleRate(double sampleRate)
		{
			long roundedRate = (long)Math.Round(sampleRate);
			if (roundedRate >= 1000000L)
			{
				return MainForm.FormatScaledValue(roundedRate, 1000000L, 6, "兆样本每秒");
			}
			if (roundedRate >= 1000L)
			{
				return MainForm.FormatScaledValue(roundedRate, 1000L, 3, "千样本每秒");
			}
			return roundedRate.ToString(CultureInfo.InvariantCulture) + " 样本每秒";
		}

		/// <summary>
		/// F2 已经先念“采样率”，因此这里只念量级单位，避免“采样率 2点4 兆样本每秒”
		/// 这种重复且容易被读屏在长句中截断的表述。
		/// </summary>
		private static string FormatSampleRateSummary(double sampleRate)
		{
			long roundedRate = (long)Math.Round(sampleRate);
			if (roundedRate >= 1000000L)
			{
				return MainForm.FormatScaledValue(roundedRate, 1000000L, 6, "兆");
			}
			if (roundedRate >= 1000L)
			{
				return MainForm.FormatScaledValue(roundedRate, 1000L, 3, "千");
			}
			return roundedRate.ToString(CultureInfo.InvariantCulture) + " 样本每秒";
		}

		private static double ParseSampleRate(string text)
		{
			if (string.IsNullOrEmpty(text))
			{
				return 0.0;
			}
			string normalized = MainForm.NormalizeDecimalPointText(text).Trim();
			Match match = Regex.Match(normalized, "^([0-9]+(?:\\.[0-9]+)?)\\s*(样本每秒|千样本每秒|兆样本每秒|sample/sec|ksample/sec|Msample/sec)$", RegexOptions.IgnoreCase);
			if (!match.Success)
			{
				double rawValue;
				return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out rawValue) ? rawValue : 0.0;
			}
			double value = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
			switch (match.Groups[2].Value.ToLowerInvariant())
			{
			case "千样本每秒":
			case "ksample/sec":
				return value * 1000.0;
			case "兆样本每秒":
			case "msample/sec":
				return value * 1000000.0;
			default:
				return value;
			}
		}

		/// <summary>当前解调模式，取已选中的模式按钮的名字（"NFM 窄带调频"这种）。没选中返回 null。</summary>
		private string DescribeDemodulator()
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
				if (buttons[i] != null && buttons[i].Checked)
				{
					string accessibleName = buttons[i].AccessibleName;
					return string.IsNullOrEmpty(accessibleName) ? buttons[i].Text : accessibleName;
				}
			}
			return null;
		}

		/// <summary>
		/// 当前 RTL-SDR 走的是哪条采样路径：正交采样（调谐器工作，24 兆赫以上）还是
		/// 直接采样（调谐器旁路，24 兆赫以下）。
		/// 盲人看不到设备面板里的下拉框，调低频率之后不知道现在到底切没切过去，
		/// 也不知道为什么射频增益忽然调不动了，所以状态播报里带一句。
		/// 非 RTL-SDR 信号源返回 null——别的设备没有这个概念，不该多念。
		/// </summary>
		private string DescribeSamplingMode()
		{
			if (this.iqSourceComboBox == null || this.iqSourceComboBox.SelectedItem == null)
			{
				return null;
			}
			if (this.iqSourceComboBox.SelectedItem.ToString().IndexOf("RTL", StringComparison.OrdinalIgnoreCase) < 0)
			{
				return null;
			}
			int num = Utils.GetIntSetting("rtl.samplingMode", 0);
			bool flag;
			if (num == 1 || num == 2)
			{
				flag = true;
			}
			else if (num == 3)
			{
				flag = this.vfoFrequencyEdit.Frequency < MainForm.RtlDirectSamplingThresholdHz;
			}
			else
			{
				flag = false;
			}
			return flag ? "直接采样" : "正交采样";
		}

		/// <summary>
		/// 只在采样路径真的翻转时给一句提示。每次调频率都念"正交采样"太啰嗦，
		/// 用户需要的只是"刚才那一下切过去了"这个信号。没有翻转返回 null。
		/// </summary>
		private string DescribeSamplingSwitchHint()
		{
			string text = this.DescribeSamplingMode();
			if (text == null)
			{
				this._lastDirectSamplingState = null;
				return null;
			}
			bool flag = text == "直接采样";
			bool? lastDirectSamplingState = this._lastDirectSamplingState;
			this._lastDirectSamplingState = flag;
			if (lastDirectSamplingState.HasValue && lastDirectSamplingState.Value != flag)
			{
				return flag ? "，已切到直接采样，短波和中波可以收" : "，已切回正交采样";
			}
			return null;
		}

		/// <summary>带宽按量级念：不足 1 千赫用赫，1 兆赫以下用千赫，否则用兆赫。</summary>
		private static string FormatBandwidth(int hertz)
		{
			if (hertz < 1000)
			{
				return hertz + " 赫";
			}
			if (hertz < 1000000)
			{
				return MainForm.FormatRoundedBandwidth(hertz, 1000L, "千赫");
			}
			return MainForm.FormatRoundedBandwidth(hertz, 1000000L, "兆赫");
		}

		/// <summary>带宽全局统一保留一位小数；整数部分不补点零。</summary>
		private static string FormatRoundedBandwidth(long hertz, long unit, string unitName)
		{
			long tenths = (long)Math.Round((double)hertz / (double)unit * 10.0, MidpointRounding.AwayFromZero);
			long whole = tenths / 10L;
			long fraction = tenths % 10L;
			if (fraction == 0L)
			{
				return whole + " " + unitName;
			}
			return whole + "点" + fraction + " " + unitName;
		}

		/// <summary>
		/// 波段切换的起始频率需要比 F2 的 0.1 兆赫精度更细，避免 526.5 千赫
		/// 被读成 500 千赫。该格式只用于波段切换和越界回起点提示。
		/// </summary>
		private static string FormatFrequencyForBand(long hertz)
		{
			if (hertz < 1000L)
			{
				return hertz + " 赫";
			}
			if (hertz < 1000000L)
			{
				return MainForm.FormatScaledValue(hertz, 1000L, 3, "千赫");
			}
			return MainForm.FormatScaledValue(hertz, 1000000L, 6, "兆赫");
		}

		/// <summary>频率步进不是带宽，保留原有精度，避免 6.25 千赫被误读成 6.3 千赫。</summary>
		private static string FormatFrequencyStep(int hertz)
		{
			// 与波段上下限同一套拼法（同一份规则只留一处），这里只是保留原来的调用名。
			return MainForm.FormatFrequencyForBand(hertz);
		}

		private static string FormatScaledValue(long value, long unit, int fractionDigits, string unitName)
		{
			long whole = value / unit;
			long fraction = value % unit;
			if (fraction == 0)
			{
				return whole + " " + unitName;
			}
			string fractionText = fraction.ToString(CultureInfo.InvariantCulture)
				.PadLeft(fractionDigits, '0')
				.TrimEnd('0');
			return whole + "点" + AccessibilityAnnouncer.ReadFractionDigits(fractionText) + " " + unitName;
		}

		/// <summary>
		/// F1：只念当前位置用得上的那几条。
		/// 完整清单三千八百字、按实测语速要念五分半——那不是一个能听完的长度，
		/// 所以日常走这里，全量退到 Ctrl+Shift+F1 作兜底。
		/// </summary>
		private void AnnounceShortcutHelp()
		{
			string text;
			if (this._waterfallReaderActive)
			{
				text = "瀑布区。左右键沿频率移动，上下键回看时间，上键更新、下键更早。";
				text += "Home 和 End 到频率两端，F5 刷新快照，空格把电台调到当前频率。Tab 或 Escape 退出。";
			}
			else if (this._spectrumReaderActive)
			{
				text = "频谱区。左右键按当前步进移动光标，Home 和 End 到显示范围两端，空格把电台调到光标所在频率，Ctrl 加 P 念当前范围最强的信号。Tab 或 Escape 退出。";
			}
			else if (this._recordingListActive)
			{
				text = "录音列表。上下键逐条浏览，Home 和 End 到两端，回车或空格用系统播放器播放这一条。";
				text += "列表按录音时间倒序，第 1 个就是最新的，念的是时间、频率、模式和时长。Tab 或 Escape 退出。";
			}
			else if (this._favoriteListActive)
			{
				text = "收藏列表。上下键逐条浏览，Home 和 End 到两端，空格把电台调到这一条，Delete 删除这一条，N 起名或改备注，L 切换按频率或按名字排序，E 导出全部收藏，I 导入收藏文件。Tab 或 Escape 退出。";
			}
			else if (this._signalListActive)
			{
				text = "信号列表。上下键逐条浏览，Home 和 End 到两端，空格把电台调到这里，R 重新扫描，L 在按强度和按频率之间切换排序，Ctrl 加 Shift 加 E 存成文本文件，A 把列表里的信号全部加入收藏。Tab 或 Escape 退出。";
			}
			else if (this._tourListening)
			{
				text = "巡听中。空格跳到下一个，左方向键回上一个，Escape 停止。停留中自己调了频率，巡听就停在那儿。";
			}
			else if (this._scanActive)
			{
				// 这个标志同时覆盖 F9 的单波段预扫和裸 S 的全扫，所以只说两者都成立的话。
				text = "扫描中。按 Escape 立刻停止；全频段扫描时再按 S 也能停。已经扫到的会进信号列表。";
			}
			else
			{
				text = "常用键位。F2 汇报当前设置，F3 和 F4 调音量，F5 收藏列表，F6 频谱区，F7 瀑布区，F8 信号列表，F9 巡听，F10 录音列表，单按 S 全频段扫描，Ctrl 加 Shift 加 G 输入频率。";
				text += "进入某个区域后按 F1，只念那个区域的键。";
			}
			// 这两句每个界面都成立，放在分支外面，省得六份各写一遍还写漏。
			text += "念不完按 Escape 打断，F11 重听上一句，F12 往新走。";
			text += "全部键位按 Ctrl 加 Shift 加 F1。";
			this._accessibilityAnnouncer.Announce(text, false);
		}

		/// <summary>Ctrl+Shift+F1：完整键位清单，三千八百字、约五分半。只作兜底，日常用 F1。</summary>
		private void AnnounceFullShortcutHelp()
		{
			string text = "完整键位清单。单按 F1 只念当前位置相关的几条。";
			text += "Ctrl 加 Shift 加 G 直接输入频率，可以带 K 或 M 做单位，例如 118M；不带单位按赫兹处理，带小数就必须写单位。结尾还能带模式，一次把频率和解调方式都定下来：AM、FM、NFM、LSB、USB、CW，例如 118.1AM 是 118.1 兆赫调幅，99.5FM 是调频广播；带模式又带小数点、没写单位时按兆赫算，播报会把完整频率念出来，猜错一听就知道。不想记频率就写波段名，例如 49米、业余40米、航空通信、中波广播，程序会跳到这个波段的中间，并用这个波段常用的解调方式。";
			text += "F5 打开或关闭收藏列表：上下键浏览，Home 和 End 到两端，空格把电台调到这一条，Delete 删除这一条，N 起名或改备注，L 在按频率和按名字之间切换排序，退出列表会复位成按频率；E 把全部收藏导出成收藏电台文件夹里的一个文本文件，I 选一个这样的文本文件导入，同一频率的更新模式和设置，新频率直接加进来，Escape 退出。";
			text += "F8 打开或关闭信号列表：上下键浏览，Home 和 End 到两端，空格把电台调到该信号，R 重新扫描，L 在按强度和按频率之间切换排序，A 把列表里的信号全部加入收藏（已有的频率跳过），进列表默认按强度，Escape 退出。";
			text += "F10 打开或关闭录音列表：上下键浏览，Home 和 End 到两端，回车用系统播放器播放，Escape 退出。列表在打开那一刻扫描文件夹，刚录完的文件退出再按一次就能看到。";
			text += "F9 巡听当前波段：先扫一遍，再逐个停在信号上让你听，Ctrl 加 F9 是循环巡听，Escape 停止。扫描结果同时进入信号列表，听完按 F8 还能翻。";
			text += "松掉修饰键单按 S 是全频段扫描：按频率升序把三十二个波段各扫一遍，每一段都自动换成那一段自己的解调模式和带宽，预计两分钟左右。扫描中每开始一段会念第几段和波段名；再按 S 或按 Escape 立刻停止，已经扫到的会进信号列表，按频率从低到高排，按 L 可以改成按强度。扫完频率、中心、模式、带宽、音量和静音都会回到开扫前。正在录音时不让开扫，守听和信号监视会被自动暂停，扫完恢复。";
			text += "Ctrl 加 Shift 加 E 把信号列表存成文本文件，放在程序目录的信号列表文件夹里，扫描结果离开列表或退出程序都还在；文件名带时分秒，每按一次新增一个文件。";
			text += "Shift 加 E 把当前全部设置存成一份文本快照，放在程序目录的设置快照文件夹里。想改参数又怕改乱，先按一下存个底，改坏了照着文件一条条调回去。";
			text += "全局频率快捷键：Ctrl 加 Shift 加上下键调谐频率，Ctrl 加 Shift 加左右键调整频率步进。";
			text += "Ctrl 加 Shift 加 Home 增大带宽，End 减小带宽。";
			text += "Ctrl 加 Shift 加上翻页键增大射频增益，下翻页键减小射频增益。";
			text += "上面这些也都能精调：按住 Shift 加上下键，频率一次走当前步进的十分之一；加 Home 或 End，带宽一次约变百分之一。射频增益按设备档位走，没有更细的台阶。";
			text += "等幅报的音调：Ctrl 加 Shift 加加号增大、加减号减小，只在 CW 模式下有意义。";
			text += "切到 CW 以后听不到声音、或者声音尖得听不清，先调这个，范围是正负五十到两千赫。";

			text += "Ctrl 加 Shift 加空格 开始或停止接收。";
			text += "F3 增大音量，F4 减小音量。Ctrl 加 Shift 加 I 开始或停止监视信号强度，监视中每秒检查一次，只有出现信号、信号消失、或强度变化超过两分贝时才播报，停在空频率上不会念底噪的抖动。";
			text += "Ctrl 加 Shift 加 X 开关守听警戒，一个键循环三态：关、只看、看并录。守听只盯你正停着的这个频率，判据和信号监视一样，连续两次读数都不是底噪才算出现信号，出现和消失各念一次，衰落期三十秒内不重复念。看并录时出现信号会自动开始录音，信号消失且已录满十秒就自动停，停的时候把时长和文件位置一起念出来。换带宽、换模式、停止接收、到录音时长上限、磁盘快满这几种情况停录后，守听退回只看，不关闭。守听录音期间按 Ctrl 加 R，这一段继续录、改成手动，再按一次才停。开着守听时按 Ctrl 加 Shift 加 I 会被忽略，因为两者判据相同，同时开只会把同一句话念两遍。";
			text += "收听日志常开，不用记着打开：在一个频率上停留满十秒，离开时就记一条，写时间、频率、模式、台名、来源、时长和当时的信号判语。按 Ctrl 加 Shift 加 3 念摘要：今天记了几条、最后一次是什么、文件在哪个文件夹。日志按月一个文件，在程序目录的收听日志文件夹里，记事本就能看，删也是直接删文件。要关掉的话，在配置文件里把 A11y.ListenLog 改成 0。";
			// 停留秒数跟着配置走（A11y.TourStaySeconds，默认 10）：这里原先把「十秒」
			// 写死成「十五秒」，与播报、实际停留全对不上，改配置后更离谱。
			text += "巡听：裸 F9 先把当前波段扫一遍，再逐个停在信号上让你听，每个停" + TourStaySeconds + " 秒，按强度从强到弱，先听最强的。开始时会念一共几个、大概要多久。听的时候空格跳到下一个，左方向键回上一个，Escape 停止。Ctrl 加 F9 是循环巡听，听完最后一个回到第一个。停留中要是自己调了频率，巡听立刻停在那儿，不会过" + TourStaySeconds + " 秒又把频率抢回去。正在录音时开不了巡听，先按 Ctrl 加 R 停。想只扫不停、只看列表，用裸 S 全频段扫。";
			text += "本地数据占地方了，按住 Ctrl 和 Shift 按 9 念清单：信号列表、设置快照、收听日志、诊断日志、录音各有多少个文件、占多大，最后是收藏有几条。按数字选一类，再按同一个数字才真删，删的东西都进回收站，十秒内不确认就自动作废。六是清前四类全部，不动录音也不动收藏；收藏单独按九。正在录音时清不了录音，先按 Ctrl 加 R 停。";
			text += "在 NFM 或 AM 模式下，Ctrl 加 Shift 加 Q 开关静噪，Ctrl 加 Shift 加 F3 增大静噪阈值，加 F4 减小静噪阈值，每次五；要更细就松掉 Ctrl、只留 Shift 再按 F3 或 F4，每次一。";
			text += "AM 模式下的静噪阈值可以换算成分贝：把这个数减一百五十，零就是负一百五十，一百就是负五十。NFM 是另一套刻度，只能比大小。";
			text += "Ctrl 加 Shift 加 F5 开关自动增益。";
			text += "自动增益参数：Ctrl 加 Shift 加 F6 增大阈值，加 F7 减小阈值，每次五；加 F8 增大衰减时间，加 F9 减小衰减时间，每次五十毫秒；加 F11 增大斜率，加 F12 减小斜率，每次一。要更细就按 Shift 加同一个键：阈值每次一，衰减每次十毫秒。";
			text += "自动增益阈值念出来的数只是界面刻度，减六十才是真正的判定门限，单位是分贝满刻度。";
			text += "滤波器阶数：Ctrl 加 Shift 加 T 增大，加 Y 减小，每次一百阶；要更细就按 Shift 加同一个键，每次十阶。阶数越大滤波越陡，也越费处理器。";
			text += "解调细节开关：Ctrl 加 Shift 加 O 开关 FM 立体声，只在 WFM 下有效；加 B 循环切换滤波器窗类型，会念出名称；加 H 开关同步检波，AM、DSB、USB、LSB 可用；加 Z 开关抗衰落，要先开同步检波，并且只在 AM 或 DSB 下有效；加 M 静音或取消静音。";
			text += "频率校正：Ctrl 加 Shift 加 P 增大，加 V 减小，每次五 ppm；按住 Shift 再按同一个键是精调，每次一 ppm。加 F 只念当前值，加 0 归零。这个值是补晶振误差的，设了之后硬件收到的频率会挪动，显示频率不变；调完声音反而更差，就往反方向调。这个值和带宽、静噪一样按波段按模式各记一份，换波段会自动换成那一段存的数；某一段第一次用时从你上一次设的值起步，不会归零。程序启动时会念一次当前生效的值，不用先按键确认。";
			text += "F2 念当前状态摘要：频率、波段、模式、带宽、关键参数，加上信号强度、底噪、采样率、调谐方式；超过 24 兆赫的正交采样波段还会念当前射频增益，是自动还是多少分贝，调增益时按它核对。Ctrl 加 Shift 加 1 在详版和简版之间切换并记进配置：详版念全部，简版只念频率、波段、模式、带宽，外加停止或静音。Ctrl 加 Shift 加 F2 念本波段本模式保存的完整参数：带宽、滤波器阶数、静噪、自动增益、频率校正，换波段前想核对一遍时用。";
			text += "扫描门限：Ctrl 加 Shift 加 8 增大、加 7 减小，每次一分贝，范围二到三十，出厂默认八；它管的是高出底噪多少分贝才算有信号，扫描、信号列表、巡听、信号监视都按它判，改完立刻生效并写进配置。";
			text += "上次扫描结果：每次按 F9 扫完会自动存一份，关掉程序再打开，按 Ctrl 加 Shift 加 6 就能调出来接着听，同样能用上下键浏览、空格调到此处、按 A 加入收藏；只留最近一次非空的扫描，按 Ctrl 加 Shift 加 9 清空信号列表时会一起删掉。";
			text += "切换解调模式：Ctrl 加 Shift 加 A 是 AM，N 是 NFM，W 是 WFM，L 是 LSB，U 是 USB，D 是 DSB，C 是 CW，R 是 RAW。";
			text += "只有在 WFM 或 NFM 模式下，Ctrl 加 Shift 加斜杠才在宽带和窄带调频之间循环。";
			text += "Ctrl 加 Shift 加 J 进入上一个波段，加 K 进入下一个波段；每个波段、每种解调模式都独立保存带宽、滤波器、静噪、自动增益和频率校正等参数。切换波段只播报波段名称、频率、模式和带宽。波段内频率越界会停在最近的边界，并念出停在哪；带宽范围只约束该波段自己的原生模式，其他模式使用各自的合法带宽。";
			text += "收藏电台：Ctrl 加 Shift 加 S 收藏当前频率，同时记下当前解调模式和带宽静噪等设置；Ctrl 加 Shift 加 Delete 删除当前频率的收藏；Ctrl 加 Shift 加逗号回上一个收藏，加句号到下一个收藏，跳过去会自动切回当时的模式和设置。在同一频率上改完设置再按一次 S 就是更新这条收藏。收藏存在程序目录的收藏电台文件夹里，是一个能用记事本打开的文本文件，整个程序目录拷到别的电脑，收藏也跟着过去。";
			text += "给收藏起名字：松掉所有修饰键，单按 N。在收藏列表里按 N 改的是光标那一条，在其他地方按 N 改的是当前频率那一条；当前频率还没收藏，会先收藏再起名，一步做完。名字可以清空，清空后确认等于删掉名字。最多四十个字，不能有英文的冒号和逗号，中文标点可以。名字存在收藏文件的第 4 段，列表和逗号句号跳转都会先念名字。";
			text += "Ctrl 加 R 开始或停止录音，把解调后的声音存成 wav 文件，录音期间调音量不影响文件内容。停止接收、换带宽或换模式导致采样率变化、达到录音时长上限、磁盘快满、关闭程序，五种情况都会自动停止并说明原因；关闭程序时也会先把文件收尾保存，不会留下半截。";
			text += "Shift 加 R 打开录音文件夹。文件就在程序目录的录音文件夹里，跟着软件走，整个程序目录搬到别处录音也还在；文件名带时间、频率和解调模式，例如 SDR-20261126-194012-145.500MHz-AM.wav。";
			this._accessibilityAnnouncer.Announce(text, false);
		}

		/// <summary>把分贝值念成"负六十八 分贝"这种形式，避免读屏把负号念成"杠"。</summary>
		private static string FormatDecibels(float level)
		{
			int value = (int)Math.Round((double)level);
			if (value < 0)
			{
				return "负" + (-value) + " 分贝";
			}
			return value + " 分贝";
		}

		/// <summary>
		/// 让图标按钮同时响应回车：回车与空格发出同一次 Click，不会重复触发。
		/// 只在按下回车时手动点击一次，空格仍走 WinForms 原有路径，未改动任何既有行为。
		/// </summary>
		private void WireEnterActivation()
		{
			Button[] buttons = new Button[]
			{
				this.toggleMenuButton,
				this.playStopButton,
				this.configureSourceButton,
				this.muteButton,
				this.tuningStyleButton
			};
			for (int i = 0; i < buttons.Length; i++)
			{
				if (buttons[i] != null)
				{
					buttons[i].KeyDown += this.IconButton_KeyDown;
				}
			}
		}

		private void IconButton_KeyDown(object sender, KeyEventArgs e)
		{
			if (e.KeyCode != Keys.Enter)
			{
				return;
			}
			Button button = sender as Button;
			e.Handled = true;
			e.SuppressKeyPress = true;
			if (button != null)
			{
				button.PerformClick();
			}
		}

		/// <summary>
		/// 解调模式单选按钮补一个"回车选中"。这些按钮原生只认空格：Tab 停在 WFM 上按回车
		/// 什么都不发生，而读屏念的又是按钮名，很容易以为已经切过去了。空格行为保持原样。
		/// </summary>
		private void WireModeRadioEnterActivation()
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
				if (buttons[i] != null)
				{
					buttons[i].KeyDown += this.ModeRadioButton_KeyDown;
				}
			}
		}

		private void ModeRadioButton_KeyDown(object sender, KeyEventArgs e)
		{
			if (e.KeyCode != Keys.Enter)
			{
				return;
			}
			RadioButton radioButton = sender as RadioButton;
			if (radioButton == null)
			{
				return;
			}
			e.Handled = true;
			e.SuppressKeyPress = true;
			radioButton.Checked = true;
		}

		/// <summary>
		/// 挂上折叠面板的状态变更通知。只处理键盘开合，鼠标点击不触发播报。
		/// </summary>
		private void WireCollapsiblePanel(SDRSharp.CollapsiblePanel.CollapsiblePanel panel)
		{
			if (panel == null)
			{
				return;
			}
			panel.PanelStateChanged += this.CollapsiblePanel_PanelStateChanged;
		}

		private void CollapsiblePanel_PanelStateChanged(object sender, EventArgs e)
		{
			SDRSharp.CollapsiblePanel.CollapsiblePanel collapsiblePanel = sender as SDRSharp.CollapsiblePanel.CollapsiblePanel;
			if (collapsiblePanel == null || this._accessibilityAnnouncer == null)
			{
				return;
			}
			this._accessibilityAnnouncer.Announce(collapsiblePanel.IsCollapsed ? "已收起" : "已展开", false);
		}

		/// <summary>
		/// 争渡通道失效后的重试时机：先开 SDR# 后开争渡、或争渡重启时自动恢复。
		/// 限流 10 秒一次，避免频繁探测。
		/// </summary>
		private void MainForm_Activated(object sender, EventArgs e)
		{
			// 首次激活再收一次焦点：初始控件的赋值可能发生在 OnShown 之后。
			// 放在 ZdsrSpeech 判断之前，争渡可用时同样要执行。
			if (!this._initialFocusCleared)
			{
				this._initialFocusCleared = true;
				this.ClearInitialFocus();
			}
			if (ZdsrSpeech.IsAvailable)
			{
				return;
			}
			if ((DateTime.Now - this._lastZdsrRetry).TotalSeconds < 10.0)
			{
				return;
			}
			this._lastZdsrRetry = DateTime.Now;
			ZdsrSpeech.ResetAndRetry();
			ZdsrSpeech.TryInitialize();
		}

		private unsafe void InitializeGUI()
		{
			this._initializing = true;
			base.Icon = Resources.mainicon;
			this._sourcePanelHeight = this.sourceCollapsiblePanel.Height;
			this._modeStates[DetectorType.WFM] = MainForm.NormalizeModeState(Utils.GetIntArraySetting("wfmState", null), DetectorType.WFM, true);
			this._modeStates[DetectorType.NFM] = MainForm.NormalizeModeState(Utils.GetIntArraySetting("nfmState", null), DetectorType.NFM, true);
			this._modeStates[DetectorType.AM] = MainForm.NormalizeModeState(Utils.GetIntArraySetting("amState", null), DetectorType.AM, true);
			this._modeStates[DetectorType.LSB] = MainForm.NormalizeModeState(Utils.GetIntArraySetting("lsbState", null), DetectorType.LSB, true);
			this._modeStates[DetectorType.USB] = MainForm.NormalizeModeState(Utils.GetIntArraySetting("usbState", null), DetectorType.USB, true);
			this._modeStates[DetectorType.DSB] = MainForm.NormalizeModeState(Utils.GetIntArraySetting("dsbState", null), DetectorType.DSB, true);
			this._modeStates[DetectorType.CW] = MainForm.NormalizeModeState(Utils.GetIntArraySetting("cwState", null), DetectorType.CW, true);
			this._modeStates[DetectorType.RAW] = MainForm.NormalizeModeState(Utils.GetIntArraySetting("rawState", null), DetectorType.RAW, true);
			this.LoadBandRuntimeStates();
			this.LoadFavoriteStations();
			this.LoadBandVolumes();
			this.LoadBandFrontendStates();
			// 详略档：只有写成 brief 才算简版，配置缺省（老配置、没写过）或写错都按详版走。
			this._statusDetailBrief = string.Equals(Utils.GetStringSetting(MainForm.StatusDetailSettingKey, "full"), "brief", StringComparison.OrdinalIgnoreCase);
			ThreadPool.QueueUserWorkItem(this.TuneThreadProc);
			string stringSetting = Utils.GetStringSetting("stepSizes", "1 Hz,10 Hz,100 Hz,500 Hz,1 kHz,2.5 kHz,5 kHz,6.25 kHz,7.5 kHz,8.33 kHz,9 kHz,10 kHz,12.5 kHz,15 kHz,20 kHz,25 kHz,30 kHz,50 kHz,100 kHz,150 kHz,200 kHz,250 kHz,300 kHz,350 kHz,400 kHz,450 kHz,500 kHz");
			string[] configuredSteps = stringSetting.Split(',');
			string[] localizedSteps = new string[configuredSteps.Length];
			for (int i = 0; i < configuredSteps.Length; i++)
			{
				string item = configuredSteps[i].Trim();
				int stepHz = MainForm.ParseStepSize(item);
				localizedSteps[i] = (stepHz > 0) ? MainForm.FormatFrequencyStep(stepHz) : item;
			}
			this.stepSizeComboBox.Items.AddRange(localizedSteps);
			this._tuningStyle = (TuningStyle)Utils.GetIntSetting("tuningStyle", 0);
			int num = 0;
			int num2 = -1;
			List<AudioDevice> devices = AudioDevice.GetDevices(DeviceDirection.Input);
			string stringSetting2 = Utils.GetStringSetting("inputDevice", string.Empty);
			for (int i = 0; i < devices.Count; i++)
			{
				this.inputDeviceComboBox.Items.Add(devices[i]);
				if (devices[i].IsDefault)
				{
					num = i;
				}
				if (devices[i].ToString() == stringSetting2)
				{
					num2 = i;
				}
			}
			if (this.inputDeviceComboBox.Items.Count > 0)
			{
				this.inputDeviceComboBox.SelectedIndex = ((num2 >= 0) ? num2 : num);
			}
			num = 0;
			devices = AudioDevice.GetDevices(DeviceDirection.Output);
			stringSetting2 = Utils.GetStringSetting("outputDevice", string.Empty);
			for (int j = 0; j < devices.Count; j++)
			{
				this.outputDeviceComboBox.Items.Add(devices[j]);
				if (devices[j].IsDefault)
				{
					num = j;
				}
				if (devices[j].ToString() == stringSetting2)
				{
					num2 = j;
				}
			}
			if (this.outputDeviceComboBox.Items.Count > 0)
			{
				this.outputDeviceComboBox.SelectedIndex = ((num2 >= 0) ? num2 : num);
			}
			this._streamControl.BufferNeeded += this.ProcessBuffer;
			this.DetectorType = (DetectorType)Utils.GetIntSetting("detectorType", 2);
			this.modeRadioButton_CheckStateChanged(null, null);
			this.filterBandwidthNumericUpDown_ValueChanged(null, null);
			this.filterOrderNumericUpDown_ValueChanged(null, null);
			this.filterTypeComboBox_SelectedIndexChanged(null, null);
			this.cwShiftNumericUpDown_ValueChanged(null, null);
			this.agcCheckBox.Checked = Utils.GetBooleanSetting("useAGC");
			this.agcCheckBox_CheckedChanged(null, null);
			this.agcThresholdNumericUpDown.Value = MainForm.ClampControlValue(this.agcThresholdNumericUpDown, Utils.GetIntSetting("agcThreshold", -50));
			this.agcThresholdNumericUpDown_ValueChanged(null, null);
			this.agcDecayNumericUpDown.Value = Utils.GetIntSetting("agcDecay", 100);
			this.agcDecayNumericUpDown_ValueChanged(null, null);
			this.agcSlopeNumericUpDown.Value = Utils.GetIntSetting("agcSlope", 0);
			this.agcSlopeNumericUpDown_ValueChanged(null, null);
			this.agcUseHangCheckBox.Checked = Utils.GetBooleanSetting("agcHang");
			this.agcUseHangCheckBox_CheckedChanged(null, null);
			this.ResetFrequency(0L);
			this.frequencyShiftNumericUpDown.Value = Utils.GetLongSetting("frequencyShift", 0L);
			this.frequencyShiftNumericUpDown_ValueChanged(null, null);
			this.frequencyShiftCheckBox.Checked = Utils.GetBooleanSetting("frequencyShiftEnabled");
			this.frequencyShiftCheckBox_CheckStateChanged(null, null);
			this.swapIQCheckBox.Checked = Utils.GetBooleanSetting("swapIQ");
			this.swapIQCheckBox_CheckedChanged(null, null);
			this.correctIQCheckBox.Checked = Utils.GetBooleanSetting("correctIQ");
			this.autoCorrectIQCheckBox_CheckStateChanged(null, null);
			this.markPeaksCheckBox.Checked = Utils.GetBooleanSetting("markPeaks");
			this.markPeaksCheckBox_CheckedChanged(null, null);
			this.fmStereoCheckBox.Checked = Utils.GetBooleanSetting("fmStereo");
			this.fmStereoCheckBox_CheckedChanged(null, null);
			this.filterAudioCheckBox.Checked = Utils.GetBooleanSetting("filterAudio");
			this.filterAudioCheckBox_CheckStateChanged(null, null);
			this.unityGainCheckBox.Checked = Utils.GetBooleanSetting("unityGain");
			this.unityGainCheckBox_CheckStateChanged(null, null);
			this.audioGainTrackBar.Value = Utils.GetIntSetting("audioGain", 50);
			this.audioGainTrackBar_ValueChanged(null, null);
			this._vfo.Muted = Utils.GetBooleanSetting("AudioIsMuted");
			this.UpdateMuteButton();
			this.latencyNumericUpDown.Value = Utils.GetIntSetting("latency", 100);
			double configuredAudioSampleRate = MainForm.ParseSampleRate(Utils.GetStringSetting("sampleRate", "48000 sample/sec"));
			this.sampleRateComboBox.Text = MainForm.FormatSampleRate((configuredAudioSampleRate > 0.0) ? configuredAudioSampleRate : 48000.0);
			base.WindowState = (FormWindowState)Utils.GetIntSetting("windowState", 0);
			this._usableSpectrumWidth = Utils.GetIntSetting("spectrumWidth", 48000);
			this.spectrumAnalyzer.SpectrumWidth = this._usableSpectrumWidth;
			this.waterfall.SpectrumWidth = this._usableSpectrumWidth;
			this.lockCarrierCheckBox.Checked = Utils.GetBooleanSetting("lockCarrier");
			this.lockCarrierCheckBox_CheckedChanged(null, null);
			this.useAntiFadingCheckBox.Checked = Utils.GetBooleanSetting("useAntiFading");
			this.useAntiFadingCheckBox_CheckedChanged(null, null);
			// 全局控件先按配置初始化，再恢复当前解调模式的完整快照；
			// 否则 AGC、立体声、音频滤波等模式参数会被旧的全局值覆盖。
			this.SetModeState(this._modeStates[this._vfo.DetectorType]);
			this.ApplyBandwidthToViews();
			int[] intArraySetting = Utils.GetIntArraySetting("windowPosition", null);
			if (intArraySetting != null)
			{
				this._lastLocation.X = intArraySetting[0];
				this._lastLocation.Y = intArraySetting[1];
				base.Location = this._lastLocation;
			}
			else
			{
				this._lastLocation = base.Location;
			}
			int[] intArraySetting2 = Utils.GetIntArraySetting("windowSize", null);
			if (intArraySetting2 != null)
			{
				this._lastSize.Width = intArraySetting2[0];
				this._lastSize.Height = intArraySetting2[1];
				base.Size = this._lastSize;
			}
			else
			{
				this._lastSize = base.Size;
			}
			this.spectrumSplitter.SplitPosition = Utils.GetIntSetting("splitterPosition", this.spectrumSplitter.SplitPosition);
			this._waterfallTimer = new System.Windows.Forms.Timer(this.components);
			this._waterfallTimer.Tick += this.waterfallTimer_Tick;
			this._waterfallTimer.Enabled = true;
			this._spectrumAnalyzerTimer = new System.Windows.Forms.Timer(this.components);
			this._spectrumAnalyzerTimer.Tick += this.spectrumAnalyzerTimer_Tick;
			this._spectrumAnalyzerTimer.Interval = 20;
			this._spectrumAnalyzerTimer.Enabled = true;
			this.viewComboBox.SelectedIndex = Utils.GetIntSetting("fftView", 2);
			this.fftResolutionComboBox.SelectedIndex = Utils.GetIntSetting("fftResolution", 6);
			this.fftWindowComboBox.SelectedIndex = Utils.GetIntSetting("fftWindowType", 3);
			this.spectrumStyleComboBox.SelectedIndex = Utils.GetIntSetting("spectrumStyle", 3);
			this.spectrumStyleComboBox_SelectedIndexChanged(null, null);
			this.fftSpeedTrackBar.Value = Utils.GetIntSetting("fftSpeed", 40);
			this.fftSpeedTrackBar_ValueChanged(null, null);
			this.fftContrastTrackBar.Value = Utils.GetIntSetting("fftContrast", 0);
			this.fftContrastTrackBar_Changed(null, null);
			this.spectrumAnalyzer.Attack = (float)Utils.GetDoubleSetting("spectrumAnalyzer.attack", 0.5);
			this.sAttackTrackBar.Value = (int)(this.spectrumAnalyzer.Attack * (float)this.sAttackTrackBar.Maximum);
			this.spectrumAnalyzer.Decay = (float)Utils.GetDoubleSetting("spectrumAnalyzer.decay", 0.45);
			this.sDecayTrackBar.Value = (int)(this.spectrumAnalyzer.Decay * (float)this.sDecayTrackBar.Maximum);
			this.waterfall.Attack = (float)Utils.GetDoubleSetting("waterfall.attack", 0.9);
			this.wAttackTrackBar.Value = (int)(this.waterfall.Attack * (float)this.wAttackTrackBar.Maximum);
			this.waterfall.Decay = (float)Utils.GetDoubleSetting("waterfall.decay", 0.5);
			this.wDecayTrackBar.Value = (int)(this.waterfall.Decay * (float)this.wDecayTrackBar.Maximum);
			this.useTimestampsCheckBox.Checked = Utils.GetBooleanSetting("useTimeMarkers");
			this.useTimestampCheckBox_CheckedChanged(null, null);
			this.fftOffsetTrackBar.Value = Utils.GetIntSetting("fftDisplayOffset", 0);
			this.fftOffsetTrackBar_Scroll(null, null);
			this.fftRangeTrackBar.Value = Utils.GetIntSetting("fftDisplayRange", 13);
			this.fftRangeTrackBar_Scroll(null, null);
			this.LoadSource("AIRSPY", new AirspyIO(), 2147483647);
			this.LoadSource("AIRSPY HF+", new AirspyHFIO(), 2147483647);
			this.LoadSource("Spy Server", new SpyServerIO(), 2147483647);
			this.LoadSource("UHD / USRP", "SDRSharp.USRP.UsrpIO,SDRSharp.USRP", 10);
			this.LoadSource("HackRF", "SDRSharp.HackRF.HackRFIO,SDRSharp.HackRF", 10);
			this.LoadSource("RTL-SDR (R820T)", "SDRSharp.R820T.RtlSdrIO,SDRSharp.R820T", 10);
			this.LoadSource("RTL-SDR (USB)", "SDRSharp.RTLSDR.RtlSdrIO,SDRSharp.RTLSDR", 10);
			this.LoadSource("RTL-SDR (TCP)", "SDRSharp.RTLTCP.RtlTcpIO,SDRSharp.RTLTCP", 10);
			this.LoadSource("FUNcube Dongle Pro", "SDRSharp.FUNcube.FunCubeIO,SDRSharp.FUNcube", 10);
			this.LoadSource("FUNcube Dongle Pro+", "SDRSharp.FUNcubeProPlus.FunCubeProPlusIO,SDRSharp.FUNcubeProPlus", 10);
			this.LoadSource("SoftRock (Si570)", "SDRSharp.SoftRock.SoftRockIO,SDRSharp.SoftRock", 10);
			this.LoadSource("RFSPACE SDR-IQ (USB)", "SDRSharp.SDRIQ.SdrIqIO,SDRSharp.SDRIQ", 10);
			this.LoadSource("RFSPACE Networked Radios", "SDRSharp.SDRIP.SdrIpIO,SDRSharp.SDRIP", 10);
			this.LoadSource("AFEDRI Networked Radios", "SDRSharp.AfedriSDRNet.AfedriSdrNetIO,SDRSharp.AfedriSDRNet", 10);
			this.LoadSource("File Player", "SDRSharp.WAVPlayer.WAVFileIO,SDRSharp.WAVPlayer", 10);
			NameValueCollection nameValueCollection = (NameValueCollection)ConfigurationManager.GetSection("frontendPlugins");
			foreach (string key in nameValueCollection.Keys)
			{
				string text = nameValueCollection[key];
				if (!this.IsFrontEndTypeLoaded(text))
				{
					this.LoadSource(key, text, 0);
				}
			}
			this.iqSourceComboBox.Items.Add("IQ 文件（*.wav）");
			this.iqSourceComboBox.Items.Add("声卡 IQ 输入");
			this._waveFile = Utils.GetStringSetting("waveFile", string.Empty);
			int intSetting = Utils.GetIntSetting("iqSource", this.iqSourceComboBox.Items.Count - 1);
			this.iqSourceComboBox.SelectedIndex = ((intSetting < this.iqSourceComboBox.Items.Count) ? intSetting : (this.iqSourceComboBox.Items.Count - 1));
			this.ResetFrequency(Utils.GetLongSetting("centerFrequency", this._centerFrequency));
			long longSetting = Utils.GetLongSetting("vfo", this._centerFrequency);
			this.vfoFrequencyEdit.Frequency = longSetting;
			this._tooltip.SetToolTip(this.playStopButton, "开始");
			this._tooltip.SetToolTip(this.logoPictureBox, "访问官方网站，了解我们的高性能收音机");
			this.UpdateTuningStyle();
			bool visible = !Utils.GetBooleanSetting("menuIsHidden");
			this.scrollPanel.Visible = visible;
			this.menuSpacerPanel.Visible = visible;
			this.rightTableLayoutPanel.Visible = visible;
			this._tooltip.SetToolTip(this.toggleMenuButton, "菜单");
			// 启动时先把当前频率归到它所属的波段。否则 _activeBandIndex 会一直是 -1：
			// F2 不念波段名、Ctrl+F2 说“未进入任何波段”，而保存又跳过波段表，
			// 读写的都是所有波段共用的那一份全局模板——这就是“念的不是当前波段”的来源。
			this.ActivateBandForCurrentFrequency();
			this.RestoreCurrentModeBandwidth();
			this._bandwidthUserAdjusted = false;
			this._initializing = false;
			// 最后一步：把解调模式归到本波段自己的原生模式。
			this.AlignModeWithActiveBand();
		}

		/// <summary>
		/// 启动时把解调模式对齐到当前波段在波段表里定义的原生模式。
		/// 全局 detectorType 记的是“上次退出时用的模式”，可能是在别的波段临时试的
		/// （例如在 28 兆试过 WFM 200 千赫）。照它开场，业余10米 就会以 WFM 启动。
		/// 频率不动，只切模式并把该波段该模式的参数整份应用。
		/// </summary>
		private void AlignModeWithActiveBand()
		{
			if (this._vfo == null || this._initializing)
			{
				return;
			}
			if (this._activeBandIndex < 0 || this._activeBandIndex >= MainForm._bandPresets.Length)
			{
				return;
			}
			DetectorType native = MainForm._bandPresets[this._activeBandIndex].Mode;
			if (this._vfo.DetectorType == native)
			{
				// 模式本来就等于本波段原生模式，上面 SelectModeRadioButton 那条路不会触发，
				// 而 InitializeGUI 里的 SetModeState 用的是**所有波段共用**的全局模板。
				// 结果是本波段自己那一格只有带宽被单独恢复过，静噪开关与阈值、步进、
				// 滤波类型、AGC、频偏这些全停在全局模板上——表现就是「中波关掉静噪，
				// 退出再进来又自己开了」。这里按同一格补装一次，和切模式进波段用同一份数据。
				this.ApplyActiveBandStateForNativeMode();
				return;
			}
			RadioButton modeButton = this.FindModeRadioButton(native);
			if (modeButton == null)
			{
				return;
			}
			if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("BAND ALIGN idx=" + this._activeBandIndex + " from=" + this._vfo.DetectorType
					+ " to=" + native + " freq=" + this.Frequency);
			}
			this.SelectModeRadioButton(modeButton);
		}

		/// <summary>
		/// 波段归属已经确定、解调模式又正好等于该波段原生模式时，把这一格的完整参数
		/// 装回界面。模式不同的时候由 SelectModeRadioButton 装同一格，不走这里；
		/// 只有「模式已经对了」这一条路以前只恢复了带宽，其余参数会停在全局模式模板上。
		/// 返回是否真的装了。
		/// </summary>
		private bool ApplyActiveBandStateForNativeMode()
		{
			if (this._vfo == null || this._initializing)
			{
				return false;
			}
			if (this._activeBandIndex < 0 || this._activeBandIndex >= MainForm._bandPresets.Length)
			{
				return false;
			}
			DetectorType native = MainForm._bandPresets[this._activeBandIndex].Mode;
			if (this._vfo.DetectorType != native)
			{
				return false;
			}
			int[] state = this.GetBandModeState(this._activeBandIndex, native);
			if (state == null)
			{
				return false;
			}
			this.SetModeState(state);
			if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("BAND STATE APPLY idx=" + this._activeBandIndex + " mode=" + native
					+ " bw=" + state[0] + " squelch=" + state[4] + " thr=" + state[3]);
			}
			return true;
		}

		private void LoadSource(string name, string fqdn, int access)
		{
			try
			{
				IFrontendController controller = (IFrontendController)this.LoadExtension(fqdn);
				this.LoadSource(name, controller, access);
			}
			catch (Exception)
			{
			}
		}

		private void LoadSource(string name, IFrontendController controller, int access)
		{
			if (access > 0)
			{
				ISampleRateChangeSource sampleRateChangeSource = controller as ISampleRateChangeSource;
				if (sampleRateChangeSource != null)
				{
					sampleRateChangeSource.SampleRateChanged += this.frontendController_SampleRateChanged;
				}
				IFFTSource iFFTSource = controller as IFFTSource;
				if (iFFTSource != null)
				{
					iFFTSource.FFTAvailable += this.frontendController_FFTAvailable;
				}
				IControlAwareObject controlAwareObject = controller as IControlAwareObject;
				if (controlAwareObject != null)
				{
					controlAwareObject.SetControl(this._sharpControlProxy);
				}
				this._builtinControllers.Add(controller);
			}
			this._frontendControllers.Add(name, controller);
			this.iqSourceComboBox.Items.Add(name);
		}

		private void MainForm_Load(object sender, EventArgs e)
		{
			this.InitialiseSharpPlugins();
			this.UpdateAudioInputVisibility();
			this.scrollPanel.VerticalScroll.Value = Utils.GetIntSetting("menuPosition", 0);
		}

		/// <summary>
		/// 设备热插拔只在这里接一下：判定与枚举全在 MainForm.A11yDevices.cs，
		/// 这个重写只把 WM_DEVICECHANGE 转过去，其他消息一律照原样交给基类。
		/// </summary>
		protected override void WndProc(ref Message m)
		{
			base.WndProc(ref m);
			this.HandleDeviceChangeMessage(ref m);
		}

		/// <summary>
		/// 启动时只朗读窗口标题：把初始焦点停到静音的图形区，而不是停在窗体本身。
		/// 为什么不停窗体：焦点落在窗体上时读屏会再念一遍"窗口标题 + 客户端"，
		/// 实测就是标题被念两遍的那第二遍。
		/// 为什么选瀑布图：它名称留空、角色 None（见 ApplyControlAccessibleNames），
		/// 焦点落上去没有内容可念；它又是 Tab 序的第一个可聚焦控件，
		/// 停在这里再按 Tab，顺序和原版完全一致，不会跳过前面的控件。
		/// OnShown 与首次 Activated 各调一次：初始焦点的赋值时机在 WinForms 里
		/// 不保证早于 OnShown，两处都兜住，第二次之后靠 _initialFocusCleared 停手。
		/// </summary>
		private void ClearInitialFocus()
		{
			try
			{
				if (this.waterfall != null && this.waterfall.Visible)
				{
					this.waterfall.Focus();
				}
			}
			catch (Exception)
			{
			}
		}

		protected override void OnShown(EventArgs e)
		{
			base.OnShown(e);
			this.ClearInitialFocus();
			this.ScheduleAutoStart();
		}

		/// <summary>
		/// 启动即接收：窗口显示后延时 1.2 秒自动开始，让标题播报先说完。
		/// 关掉的办法是把配置里的 A11y.AutoStart 改成 False。
		/// 失败时只播报，不弹消息框——对读屏用户来说，弹窗会把焦点抢走、更难受；
		/// 一句"设备打开失败"已经足够让他知道该去查设备占用。
		/// </summary>
		private void ScheduleAutoStart()
		{
			if (this._autoStartTimer != null)
			{
				return;
			}
			this._autoStartTimer = new System.Windows.Forms.Timer();
			this._autoStartTimer.Interval = 1200;
			this._autoStartTimer.Tick += this.AutoStartTimer_Tick;
			this._autoStartTimer.Start();
		}

		private void AutoStartTimer_Tick(object sender, EventArgs e)
		{
			this._autoStartTimer.Stop();
			this._autoStartTimer.Tick -= this.AutoStartTimer_Tick;
			this._autoStartTimer.Dispose();
			this._autoStartTimer = null;
			if (this._terminated)
			{
				return;
			}
			this._startupCrashNotice = Program.ConsumeCrashNotice();
			if (!this._bandwidthUserAdjusted)
			{
				this.RestoreCurrentModeBandwidth();
			}
			// 启动装格在 InitializeGUI 里完成，那一刻 announcer 还没创建，BAND STATE APPLY 打不出来。
			// 这里补一行界面真值：查「退出再进来参数有没有回来」不必再做配置对照实验，
			// 也能直接对上 BAND SAVE 那一行看有没有存进去。
			if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled
				&& this._vfo != null && this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				int[] applied = this.GetModeState();
				this._accessibilityAnnouncer.Diag("BAND STATE STARTUP idx=" + this._activeBandIndex
					+ " mode=" + this._vfo.DetectorType
					+ " bw=" + applied[0] + " squelch=" + applied[4] + " thr=" + applied[3]
					+ " userAdj=" + (this._bandwidthUserAdjusted ? 1 : 0));
			}
			if (!Utils.GetBooleanSetting("A11y.AutoStart", true))
			{
				// 不开流就不会有"已开始接收"那句，频偏在这里单独念一次，
				// 否则关掉自动接收的用户永远听不到这个值。
				// 1.8.60：上次崩溃的提示也并进这一句，不另开一段打断。
				string startupText = this.BuildStartupPpmText();
				if (!string.IsNullOrEmpty(this._startupCrashNotice))
				{
					startupText = string.IsNullOrEmpty(startupText)
						? this._startupCrashNotice
						: (startupText + "。" + this._startupCrashNotice);
					this._startupCrashNotice = null;
				}
				if (!string.IsNullOrEmpty(startupText))
				{
					this._accessibilityAnnouncer.Announce(startupText, false);
				}
				return;
			}
			if (this._streamControl == null || this._streamControl.IsPlaying)
			{
				return;
			}
			try
			{
				this.StartRadio();
			}
			catch (Exception)
			{
				try
				{
					this.StopRadio();
				}
				catch (Exception)
				{
				}
				string failText = "设备打开失败，可能被其他程序占用";
				if (!string.IsNullOrEmpty(this._startupCrashNotice))
				{
					failText += "。" + this._startupCrashNotice;
					this._startupCrashNotice = null;
				}
				this._accessibilityAnnouncer.Announce(failText, false);
				return;
			}
			this.ScheduleAutoStartReport();
		}

		/// <summary>
		/// 开完流再等 1.5 秒，等频谱攒出几帧，然后报一次"开好了 + 这一段有没有信号"。
		/// 为什么不立刻报：刚启流时频谱数组还是空的，报信号数会永远是 0。
		/// </summary>
		private void ScheduleAutoStartReport()
		{
			this._autoStartReportTimer = new System.Windows.Forms.Timer();
			this._autoStartReportTimer.Interval = 1500;
			this._autoStartReportTimer.Tick += this.AutoStartReportTimer_Tick;
			this._autoStartReportTimer.Start();
		}

		private void AutoStartReportTimer_Tick(object sender, EventArgs e)
		{
			this._autoStartReportTimer.Stop();
			this._autoStartReportTimer.Tick -= this.AutoStartReportTimer_Tick;
			this._autoStartReportTimer.Dispose();
			this._autoStartReportTimer = null;
			if (this._terminated)
			{
				return;
			}
			if (!this._bandwidthUserAdjusted)
			{
				this.RestoreCurrentModeBandwidth();
			}
			string text = "已开始接收";
			try
			{
				if (this.spectrumAnalyzer != null && this.spectrumAnalyzer.SpectrumBinCount > 0)
				{
					int count = this.CountMergedSignalsAboveNoise();
					text += count > 0 ? ("，范围内有 " + count + " 个信号") : "，当前范围没有明显信号";
				}
			}
			catch (Exception)
			{
			}
			// 频偏没有任何界面指示，并进"已开始接收"这一句最省事：
			// 不多一段语音，也不和别的内容抢话。值为 0 时不念。
			string startupPpmText = this.BuildStartupPpmText();
			if (startupPpmText != null)
			{
				text = text + "，" + startupPpmText;
			}
			// 静音状态会写进配置、下次启动原样恢复。开着静音启动时用户只听到「已开始接收」、
			// 一点声音没有，最容易当成程序坏了；这一句必须当场说出来，别让人去按 F2 才知道。
			if (this._vfo != null && this._vfo.Muted)
			{
				text += "，注意静音开着，按 Ctrl 加 Shift 加 M 取消";
			}
			if (!string.IsNullOrEmpty(this._startupCrashNotice))
			{
				text += "。" + this._startupCrashNotice;
				this._startupCrashNotice = null;
			}
			this._accessibilityAnnouncer.Announce(text, false);
		}

		private bool IsFrontEndTypeLoaded(string fqtn)
		{
			fqtn = fqtn.Replace(" ", string.Empty);
			foreach (IFrontendController value in this._frontendControllers.Values)
			{
				if (value.GetType().AssemblyQualifiedName.Replace(" ", string.Empty).StartsWith(fqtn))
				{
					return true;
				}
			}
			return false;
		}

		private object LoadExtension(string fqtn)
		{
			string[] array = fqtn.Split(',');
			string typeName = array[0].Trim();
			string assemblyString = array[1].Trim();
			Assembly assembly = Assembly.Load(assemblyString);
			return assembly.CreateInstance(typeName);
		}

		private void frontendController_SampleRateChanged(object sender, EventArgs e)
		{
			if (base.InvokeRequired)
			{
				base.BeginInvoke((Action)delegate
				{
					this.frontendController_SampleRateChanged(sender, e);
				});
			}
			else
			{
				if (this._streamControl.IsPlaying)
				{
					this._changingSampleRate = true;
					try
					{
						this.StopRadio();
						this.StartRadio();
					}
					catch (ApplicationException ex)
					{
						this.StopRadio();
						MessageBox.Show(this, ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Hand);
					}
					finally
					{
						this._changingSampleRate = false;
					}
				}
				this.ResetFrequency(this._centerFrequency);
				this.fftZoomTrackBar.Value = 0;
			}
		}

		private void MainForm_Closing(object sender, CancelEventArgs e)
		{
			this._terminated = true;
			// 退出时把最后一段补写。放在最前面，是因为下面马上要停流，
			// 停流之后频率指针就不再代表刚才在听的那个台了。
			this.CloseListenLogSegment(DateTime.Now);
			// 关窗时先把录音收尾。不收的话 .part 永远留在磁盘上：录音不在列表里，
			// 也播不出来，用户以为录上了，其实那段声音再也找不回来。
			// 放在停流之前，是让音频回调先停、写线程再把队列写完，两边顺序不打架。
			if (this._audioRecorder != null)
			{
				this.StopRecordingAndAnnounce("程序正在关闭");
			}
			this._streamControl.Stop();
			this._fftEvent.Set();
			// 关设备前先收一次前端状态：在设备面板改过 AGC/增益、又没换波段就退出，
			// 这次快照把它记进当前波段，不丢。
			this.SnapshotCurrentBandFrontendState();
			if (this._frontendController != null)
			{
				this._frontendController.Close();
			}
			foreach (ISharpPlugin value in this._sharpPlugins.Values)
			{
				value.Close();
			}
			// 退出是落盘点，不是校准点：直接以 VFO 里的实际值为准写回本波段。
			// 原先这里先把带宽"恢复成规范值"再存，会把刚调好的值顶回模式默认值。
			if (this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				this.SaveCurrentBandState();
			}
			else
			{
				this._modeStates[this._vfo.DetectorType] = this.GetModeState();
			}
			this.SaveBandRuntimeStates();
			this.SaveFavoriteStations();
			this.SaveBandVolumes();
			this.SaveBandFrontendStates();
			Utils.SaveSetting("spectrumAnalyzer.attack", (float)this.sAttackTrackBar.Value / (float)this.sAttackTrackBar.Maximum);
			Utils.SaveSetting("spectrumAnalyzer.decay", (float)this.sDecayTrackBar.Value / (float)this.sDecayTrackBar.Maximum);
			Utils.SaveSetting("waterfall.Attack", (float)this.wAttackTrackBar.Value / (float)this.wAttackTrackBar.Maximum);
			Utils.SaveSetting("waterfall.decay", (float)this.wDecayTrackBar.Value / (float)this.wDecayTrackBar.Maximum);
			Utils.SaveSetting("useTimeMarkers", this.useTimestampsCheckBox.Checked);
			Utils.SaveSetting("fftSpeed", this.fftSpeedTrackBar.Value);
			Utils.SaveSetting("fftContrast", this.fftContrastTrackBar.Value);
			Utils.SaveSetting("fftWindowType", this.fftWindowComboBox.SelectedIndex);
			Utils.SaveSetting("spectrumStyle", this.spectrumStyleComboBox.SelectedIndex);
			Utils.SaveSetting("fftView", this.viewComboBox.SelectedIndex);
			Utils.SaveSetting("fftResolution", this.fftResolutionComboBox.SelectedIndex);
			if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("EXIT detector=" + this.DetectorType + " freq=" + this.Frequency + " band=" + this._activeBandIndex + " bandwidth=" + this.FilterBandwidth + " snap=" + (this.SnapToGrid ? "1" : "0") + " stepIndex=" + this.stepSizeComboBox.SelectedIndex + " userAdj=" + (this._bandwidthUserAdjusted ? "1" : "0"));
			}
			Utils.SaveSetting("detectorType", (int)this.DetectorType);
			Utils.SaveSetting("useAGC", this.agcCheckBox.Checked);
			Utils.SaveSetting("agcThreshold", (int)this.agcThresholdNumericUpDown.Value);
			Utils.SaveSetting("agcDecay", (int)this.agcDecayNumericUpDown.Value);
			Utils.SaveSetting("agcSlope", (int)this.agcSlopeNumericUpDown.Value);
			Utils.SaveSetting("agcHang", this.agcUseHangCheckBox.Checked);
			Utils.SaveSetting("frequencyShift", (long)this.frequencyShiftNumericUpDown.Value);
			Utils.SaveSetting("frequencyShiftEnabled", this.frequencyShiftCheckBox.Checked);
			Utils.SaveSetting("swapIQ", this.swapIQCheckBox.Checked);
			Utils.SaveSetting("correctIQ", this.correctIQCheckBox.Checked);
			Utils.SaveSetting("markPeaks", this.markPeaksCheckBox.Checked);
			Utils.SaveSetting("fmStereo", this.fmStereoCheckBox.Checked);
			Utils.SaveSetting("filterAudio", this.filterAudioCheckBox.Checked);
			Utils.SaveSetting("unityGain", this.unityGainCheckBox.Checked);
			Utils.SaveSetting("latency", (int)this.latencyNumericUpDown.Value);
			Utils.SaveSetting("sampleRate", this.sampleRateComboBox.Text);
			Utils.SaveSetting("audioGain", this.audioGainTrackBar.Value);
			Utils.SaveSetting("AudioIsMuted", this._vfo.Muted);
			Utils.SaveSetting("windowState", (int)base.WindowState);
			Utils.SaveSetting("windowPosition", Utils.IntArrayToString(this._lastLocation.X, this._lastLocation.Y));
			Utils.SaveSetting("windowSize", Utils.IntArrayToString(this._lastSize.Width, this._lastSize.Height));
			Utils.SaveSetting("collapsiblePanelStates", Utils.IntArrayToString(this.GetCollapsiblePanelStates()));
			Utils.SaveSetting("splitterPosition", this.spectrumSplitter.SplitPosition);
			Utils.SaveSetting("iqSource", this.iqSourceComboBox.SelectedIndex);
			Utils.SaveSetting("waveFile", this._waveFile ?? "");
			Utils.SaveSetting("centerFrequency", this._centerFrequency);
			Utils.SaveSetting("vfo", this.vfoFrequencyEdit.Frequency);
			Utils.SaveSetting("tuningStyle", (int)this._tuningStyle);
			Utils.SaveSetting("fftDisplayOffset", this.fftOffsetTrackBar.Value);
			Utils.SaveSetting("fftDisplayRange", this.fftRangeTrackBar.Value);
			Utils.SaveSetting("inputDevice", this.inputDeviceComboBox.SelectedItem);
			Utils.SaveSetting("outputDevice", this.outputDeviceComboBox.SelectedItem);
			Utils.SaveSetting("spectrumWidth", this.spectrumAnalyzer.SpectrumWidth);
			Utils.SaveSetting("lockCarrier", this.lockCarrierCheckBox.Checked);
			Utils.SaveSetting("useAntiFading", this.useAntiFadingCheckBox.Checked);
			Utils.SaveSetting("menuPosition", this.scrollPanel.VerticalScroll.Value);
			Utils.SaveSetting("wfmState", Utils.IntArrayToString(this._modeStates[DetectorType.WFM]));
			Utils.SaveSetting("nfmState", Utils.IntArrayToString(this._modeStates[DetectorType.NFM]));
			Utils.SaveSetting("amState", Utils.IntArrayToString(this._modeStates[DetectorType.AM]));
			Utils.SaveSetting("lsbState", Utils.IntArrayToString(this._modeStates[DetectorType.LSB]));
			Utils.SaveSetting("usbState", Utils.IntArrayToString(this._modeStates[DetectorType.USB]));
			Utils.SaveSetting("dsbState", Utils.IntArrayToString(this._modeStates[DetectorType.DSB]));
			Utils.SaveSetting("cwState", Utils.IntArrayToString(this._modeStates[DetectorType.CW]));
			Utils.SaveSetting("rawState", Utils.IntArrayToString(this._modeStates[DetectorType.RAW]));
			if (this._oldTopSplitterPosition > 0)
			{
				Utils.SaveSetting("topSplitter", this._oldTopSplitterPosition);
			}
			if (this._oldBottomSplitterPosition > 0)
			{
				Utils.SaveSetting("bottomSplitter", this._oldBottomSplitterPosition);
			}
			if (this._oldLeftSplitterPosition > 0)
			{
				Utils.SaveSetting("leftSplitter", this._oldLeftSplitterPosition);
			}
			if (this._oldRightSplitterPosition > 0)
			{
				Utils.SaveSetting("rightSplitter", this._oldRightSplitterPosition);
			}
			Utils.SaveSetting("menuIsHidden", !this.scrollPanel.Visible);
			// 诊断日志改为后台批量落盘，退出前必须显式收尾，
			// 否则最后不到一个刷盘窗口（200 毫秒）的记录会随进程一起丢掉。
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.ShutdownDiag();
			}
		}

		private void toggleMenuButton_Click(object sender, EventArgs e)
		{
			this.scrollPanel.Visible = !this.scrollPanel.Visible;
			this.menuSpacerPanel.Visible = this.scrollPanel.Visible;
			this.rightTableLayoutPanel.Visible = this.scrollPanel.Visible;
			// 键盘与鼠标共用同一个入口。切换后必须给一次听觉反馈，否则盲人用户
			// 无法判断这次按键有没有生效——设置区在屏幕左侧，看不见。
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Announce(this.scrollPanel.Visible ? "菜单已显示" : "菜单已隐藏", false);
			}
		}

		private unsafe void ProcessBuffer(Complex* iqBuffer, float* audioBuffer, int length)
		{
			// 每次音频缓冲被取走就记一笔：音频链路还活着，是判断“信号断了”还是“声音断了”的依据。
			System.Threading.Interlocked.Increment(ref this._watchdogAudioBuffers);
			if (!this.UseFFTSource && this.spectrumPanel.Visible)
			{
				this._inputBufferLength = length;
				this._fftStream.Write(iqBuffer, length);
			}
			this._vfo.ProcessBuffer(iqBuffer, audioBuffer, length);
			// 块数只能证明「音频链路在跑」，证明不了「发出来的是声音」：静噪把样本乘成 1E-15、
			// 音量归零、AGC 衰减到底，块数一样在涨，读屏用户却突然什么都听不见。
			// 这里顺手取一块里的峰值，交给看门狗判「有数据但没声音」。
			// 长度必须是「音频缓冲真正有多大」，不是 length —— length 是 IQ 输入样本数，
			// 而音频缓冲只有 length / 2^decimation * 2 个 float（StreamControl.cs:510 用的就是这个式子，
			// 同设备直通时是 length * 2，见 :450）。照 length 遍历会越过缓冲读到堆上别的对象，
			// 那些浮点位模式几乎必然大于门限，峰值就永远是「有声音」，
			// 「有数据但没声音」这条判据从头到尾都判不出来（1.8.41–1.8.43 一直如此）。
			int decimation = (this._streamControl != null)
				? (1 << this._streamControl.DecimationStageCount)
				: 1;
			int audioLength = (length / decimation) * 2;
			if (audioLength <= 0 || audioLength > length * 2)
			{
				audioLength = length * 2;
			}
			float peak = 0f;
			for (int i = 0; i < audioLength; i++)
			{
				float sample = audioBuffer[i];
				if (sample < 0f)
				{
					sample = -sample;
				}
				if (sample > peak)
				{
					peak = sample;
				}
			}
			// 采样点在音量增益上游：SDR# 交给声卡前还会乘 10^(AudioGain/10)（unityGain 关闭时）。
			// 看门狗判断的是「用户实际听到的」声音，不补这一级，弱信号在增益前只有 1e-5，
			// 音量开得再大也会被误判成静音（1.8.43 修掉越界读后暴露的次级问题）。
			float audiblePeak = peak;
			if (this._streamControl != null && this._streamControl.ScaleOutput)
			{
				double gain = Math.Pow(10.0, this._streamControl.AudioGain / 10.0);
				if (!double.IsNaN(gain) && !double.IsInfinity(gain) && gain > 0.0)
				{
					if (gain > 1000000.0)
					{
						gain = 1000000.0;
					}
					audiblePeak = (float)((double)peak * gain);
				}
			}
			// 峰值也留一份（微单位整数），静音判定触发时随日志打出来，
			// 好一眼分清是「静噪真把样本压成零」还是「底噪本来就在门限之上」。
			System.Threading.Interlocked.Exchange(ref this._watchdogLastPeakMicro, audiblePeak >= 0.000001f ? (int)(audiblePeak * 1000000f) : 0);
			System.Threading.Interlocked.Exchange(ref this._watchdogAudioAudible, audiblePeak >= MainForm.WatchdogAudiblePeak ? 1 : 0);
		}

		private unsafe void ProcessFFT(object parameter)
		{
			this._fftIsRunning = true;
			while (this._streamControl.IsPlaying && this.spectrumPanel.Visible)
			{
				this._fftResolutionLock.AcquireReaderLock(300000);
				double num = (double)this._fftBins / ((double)this._waterfallTimer.Interval * 0.001);
				double num2 = this._streamControl.SampleRate / num;
				int num3 = (int)((double)this._fftBins * num2);
				int num4 = Math.Min(num3, this._fftBins);
				int count = num3 - num4;
				if (num4 < this._fftBins)
				{
					Utils.Memcpy(this._iqPtr, this._iqPtr + num4, (this._fftBins - num4) * sizeof(Complex));
				}
				int num5 = num4;
				int num6 = 0;
				while (this._streamControl.IsPlaying && !this._terminated && num6 < num5)
				{
					int count2 = num5 - num6;
					num6 += this._fftStream.Read(this._iqPtr, this._fftBins - num5 + num6, count2);
				}
				if (this._streamControl.IsPlaying && !this._terminated)
				{
					this._fftStream.Advance(count);
					float num7 = (float)(10.0 * Math.Log10((double)this._fftBins / 2.0));
					float offset = 24f - num7 + this._fftOffset;
					Utils.Memcpy(this._fftPtr, this._iqPtr, this._fftBins * sizeof(Complex));
					Fourier.ApplyFFTWindow(this._fftPtr, this._fftWindowPtr, this._fftBins);
					Fourier.ForwardTransform(this._fftPtr, this._fftBins, true);
					Fourier.SpectrumPower(this._fftPtr, this._fftSpectrumPtr, this._fftBins, offset);
					if (num4 < this._fftBins)
					{
						int num8 = this._fftBins - num4;
						while (this._streamControl.IsPlaying && !this._terminated && this._fftStream.Length > this._inputBufferLength * 2 && this._fftStream.Length >= num8)
						{
							this._fftStream.Read(this._iqPtr + num4, num8);
						}
					}
					else
					{
						while (this._streamControl.IsPlaying && !this._terminated && this._fftStream.Length > this._inputBufferLength * 2 && this._fftStream.Length >= this._fftBins)
						{
							this._fftStream.Advance(this._fftBins);
						}
					}
					this._fftResolutionLock.ReleaseReaderLock();
					if (this._streamControl.IsPlaying && !this._terminated)
					{
						this._fftEvent.WaitOne();
					}
					continue;
				}
				this._fftResolutionLock.ReleaseReaderLock();
				break;
			}
			this._fftStream.Flush();
			this._fftIsRunning = false;
		}

		private unsafe void frontendController_FFTAvailable(object sender, ByteSamplesEventArgs e)
		{
			IFFTSource iFFTSource = this._frontendController as IFFTSource;
			if (this._fftFrames == null || this._fftFrames.BufferSize != e.Length)
			{
				this._fftFrames = new FloatCircularBuffer(e.Length, 3);
			}
			float* ptr = stackalloc float[e.Length];
			for (int i = 0; i < e.Length; i++)
			{
				ptr[i] = (float)(e.Buffer[i] * iFFTSource.FFTRange) / 255f - (float)iFFTSource.FFTRange + (float)iFFTSource.FFTOffset;
			}
			if (!this._fftFrames.Write(ptr, e.Length, false) && this._fftcorrectionFPS < 10)
			{
				this._fftcorrectionFPS++;
			}
			Interlocked.Increment(ref this._fftFramesCount);
		}

		private unsafe void RenderFFT()
		{
			if (this.spectrumPanel.Visible)
			{
				if (this.UseFFTSource)
				{
					FloatCircularBuffer fftFrames = this._fftFrames;
					if (fftFrames != null)
					{
						float* ptr = fftFrames.Acquire(false);
						if (ptr != null)
						{
							Utils.Memcpy(this._fftDisplayPtr, ptr, fftFrames.BufferSize * 4);
							fftFrames.Release();
						}
					}
				}
				if (this.waterfall.Visible)
				{
					this._fftResolutionLock.AcquireReaderLock(300000);
					this.waterfall.Render(this._fftDisplayPtr, this._fftDisplaySize);
					this._fftResolutionLock.ReleaseReaderLock();
				}
			}
		}

		private void waterfallTimer_Tick(object sender, EventArgs e)
		{
			if (this._streamControl.IsPlaying)
			{
				this.RenderFFT();
				if (this.UseFFTSource)
				{
					DateTime now = DateTime.Now;
					float num = (float)(now - this._lastFFTTick).TotalMilliseconds;
					this._lastFFTTick = now;
					int num2 = Interlocked.Exchange(ref this._fftFramesCount, 0);
					if (num2 == 0 && this._fftcorrectionFPS > -10)
					{
						this._fftcorrectionFPS--;
					}
					float num3 = (float)num2 / (num * 0.001f);
					this._fftAverageFPS += 0.1f * (num3 - this._fftAverageFPS);
					int num4 = (int)this._fftAverageFPS + this._fftcorrectionFPS;
					if (num4 > 0 && num4 <= 1000)
					{
						this._waterfallTimer.Interval = 1000 / num4;
					}
				}
				else
				{
					this._fftEvent.Set();
				}
			}
		}

		private unsafe void spectrumAnalyzerTimer_Tick(object sender, EventArgs e)
		{
			if (this._streamControl.IsPlaying && this.spectrumAnalyzer.Visible && this.spectrumPanel.Visible)
			{
				this._fftResolutionLock.AcquireReaderLock(300000);
				this.spectrumAnalyzer.Render(this._fftDisplayPtr, this._fftDisplaySize);
				this._fftResolutionLock.ReleaseReaderLock();
				this._lastSpectrumLevelUpdate = DateTime.Now;
			}
			this.DevicesTick();
			this.WatchdogTick();
			this.SignalMeterTick();
			this.WatchTick();
			this.ListenLogTick();

			// 后台播报的补发放在这一拍，它不属于任何功能开关：原先只挂在信号监视里，
			// 监视关着（默认）时，朗读期间攒下的「录音缓冲区溢出」「信号出现或消失」永远补不出来。
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.TryFlushBackground();
			}
		}

		private void iqTimer_Tick(object sender, EventArgs e)
		{
			if (this._vfo.DetectorType == DetectorType.WFM)
			{
				if (this._vfo.SignalIsStereo)
				{
					this.spectrumAnalyzer.StatusText = "((( " + this._vfo.RdsStationName + " )))";
				}
				else
				{
					this.spectrumAnalyzer.StatusText = this._vfo.RdsStationName;
				}
				if (this._vfo.RdsPICode != 0)
				{
					SpectrumAnalyzer obj = this.spectrumAnalyzer;
					obj.StatusText = obj.StatusText + " - " + string.Format("{0:X4}", this._vfo.RdsPICode);
				}
				if (!string.IsNullOrEmpty(this._vfo.RdsStationText))
				{
					SpectrumAnalyzer obj2 = this.spectrumAnalyzer;
					obj2.StatusText = obj2.StatusText + " - " + this._vfo.RdsStationText;
				}
			}
		}

		private unsafe void BuildFFTWindow()
		{
			if (!this.UseFFTSource)
			{
				float[] array = FilterBuilder.MakeWindow(this._fftWindowType, this._fftBins);
				float[] array2 = array;
				fixed (float* src = array2)
				{
					Utils.Memcpy(this._fftWindow, src, this._fftBins * 4);
				}
			}
		}

		private unsafe void InitFFTBuffers()
		{
			int length = this.UseFFTSource ? (this._frontendController as IFFTSource).DisplayPixels : this._fftBins;
			this._iqBuffer = null;
			this._fftBuffer = null;
			this._fftWindow = null;
			this._fftSpectrum = null;
			this._scaledFFTSpectrum = null;
			GC.Collect();
			this._iqBuffer = UnsafeBuffer.Create(length, sizeof(Complex));
			this._fftBuffer = UnsafeBuffer.Create(length, sizeof(Complex));
			this._fftWindow = UnsafeBuffer.Create(length, 4);
			this._fftSpectrum = UnsafeBuffer.Create(length, 4);
			this._scaledFFTSpectrum = UnsafeBuffer.Create(length, 1);
			this._iqPtr = (Complex*)(void*)this._iqBuffer;
			this._fftPtr = (Complex*)(void*)this._fftBuffer;
			this._fftWindowPtr = (float*)(void*)this._fftWindow;
			this._fftSpectrumPtr = (float*)(void*)this._fftSpectrum;
			this._scaledFFTSpectrumPtr = (byte*)(void*)this._scaledFFTSpectrum;
			this.InitDisplayFFT();
		}

		private unsafe void InitDisplayFFT()
		{
			if (this.UseFFTSource)
			{
				this._fftDisplaySize = (this._frontendController as IFFTSource).DisplayPixels;
				this._fftDisplayPtr = this._fftSpectrumPtr;
			}
			else
			{
				double num = 0.5 * (double)this._fftBins * (1.0 - (double)this._usableSpectrumWidth / this._vfo.SampleRate);
				double num2 = (double)this._fftBins / this._vfo.SampleRate * (double)this._ifOffset;
				double a = num - num2;
				this._fftDisplaySize = (int)((double)this._fftBins - 2.0 * num);
				this._fftDisplayPtr = this._fftSpectrumPtr + (int)Math.Ceiling(a);
			}
		}

		private void iqSourceComboBox_SelectedIndexChanged(object sender, EventArgs e)
		{
			this.sourceCollapsiblePanel.PanelTitle = "信号源：" + this.iqSourceComboBox.SelectedItem;
			// 窗口标题只留"SDR# v版本号"。原先还拼了" - <信号源名>"，读屏在窗口激活时
			// 会把整串念完，尾巴对用户没有增量信息（信号源名已在左侧"信号源"面板标题上）。
			this.Text = MainForm._baseTitle;
			if (this._streamControl.IsPlaying)
			{
				this.StopRadio();
			}
			try
			{
				this.Open(true);
			}
			catch (Exception ex)
			{
				if (this.SourceIsWaveFile && !this._initializing)
				{
					MessageBox.Show(ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Hand);
				}
			}
			this.NotifyPropertyChanged("SourceName");
			this.UpdateAudioInputVisibility();
		}

		private void SelectWaveFile()
		{
			if (this.openDlg.ShowDialog() == DialogResult.OK)
			{
				this.StopRadio();
				this._waveFile = this.openDlg.FileName;
			}
		}

		private void OpenWaveSource(bool refreshSource)
		{
			if (!this._initializing & refreshSource)
			{
				this.SelectWaveFile();
			}
			this._tooltip.SetToolTip(this.configureSourceButton, "选择文件");
			this.configureSourceButton.Enabled = true;
			this.sampleRateComboBox.Enabled = false;
			this.inputDeviceComboBox.Enabled = false;
			this.outputDeviceComboBox.Enabled = true;
			this.latencyNumericUpDown.Enabled = true;
			this.frequencyShiftCheckBox.Enabled = false;
			this.frequencyShiftCheckBox.Checked = false;
			this.frequencyShiftNumericUpDown.Enabled = false;
			this._tuningStyle = TuningStyle.Free;
			this.UpdateTuningStyle();
			StreamControl.ReducedBandwidth = false;
			AudioDevice audioDevice = (AudioDevice)this.outputDeviceComboBox.SelectedItem;
			if (audioDevice == null)
			{
				throw new ApplicationException("No audio playback device found.");
			}
			this._streamControl.OpenFile(this._waveFile, audioDevice.Index, (int)this.latencyNumericUpDown.Value);
			string input = Path.GetFileName(this._waveFile) ?? "";
			Match match = Regex.Match(input, "([0-9]+)kHz", RegexOptions.IgnoreCase);
			long num;
			if (match.Success)
			{
				num = int.Parse(match.Groups[1].Value) * 1000;
			}
			else
			{
				match = Regex.Match(input, "([\\-0-9]+)Hz", RegexOptions.IgnoreCase);
				num = ((!match.Success) ? 0 : long.Parse(match.Groups[1].Value));
			}
			this._ifOffset = 0;
			if (num > 0)
			{
				match = Regex.Match(input, "([\\-0-9]+)o", RegexOptions.IgnoreCase);
				if (match.Success)
				{
					this._ifOffset = int.Parse(match.Groups[1].Value);
					num -= this._ifOffset;
				}
			}
			if (refreshSource)
			{
				this.ResetFrequency(num);
			}
			this._usableSpectrumRatio = 0.9f;
			this._usableSpectrumWidth = (int)Math.Ceiling(this._streamControl.SampleRate * (double)this._usableSpectrumRatio);
			this.NotifyPropertyChanged("TunableBandwidth");
			this.InitDisplayFFT();
			this.NotifyPropertyChanged("IFOffset");
		}

		private void OpenSoundCardSource()
		{
			this._tooltip.SetToolTip(this.configureSourceButton, string.Empty);
			this.configureSourceButton.Enabled = false;
			this.inputDeviceComboBox.Enabled = true;
			this.outputDeviceComboBox.Enabled = true;
			this.sampleRateComboBox.Enabled = true;
			this.frequencyShiftCheckBox.Checked = false;
			this.frequencyShiftCheckBox.Enabled = false;
			this.frequencyShiftNumericUpDown.Enabled = false;
			this.tuningStyleButton.Enabled = false;
			this._tuningStyle = TuningStyle.Free;
			this.UpdateTuningStyle();
			StreamControl.ReducedBandwidth = false;
			AudioDevice audioDevice = (AudioDevice)this.outputDeviceComboBox.SelectedItem;
			if (audioDevice == null)
			{
				throw new ApplicationException("No audio playback device found.");
			}
			AudioDevice audioDevice2 = (AudioDevice)this.inputDeviceComboBox.SelectedItem;
			if (audioDevice == null)
			{
				throw new ApplicationException("No audio recording device found.");
			}
			double audioInputSampleRate = this.GetAudioInputSampleRate();
			this._streamControl.OpenSoundDevice(audioDevice2.Index, audioDevice.Index, audioInputSampleRate, (int)this.latencyNumericUpDown.Value);
			this._usableSpectrumRatio = 0.9f;
			this._usableSpectrumWidth = (int)Math.Ceiling(this._streamControl.SampleRate * (double)this._usableSpectrumRatio);
			this.NotifyPropertyChanged("TunableBandwidth");
			this._ifOffset = 0;
			this.NotifyPropertyChanged("IFOffset");
			this.ResetFrequency(0L);
		}

		private void OpenFrontEndSource(bool refreshSource, FrequencyInitType init)
		{
			AudioDevice audioDevice = (AudioDevice)this.outputDeviceComboBox.SelectedItem;
			if (audioDevice == null)
			{
				throw new ApplicationException("No audio playback device found.");
			}
			string key = (string)this.iqSourceComboBox.SelectedItem;
			this._frontendController = this._frontendControllers[key];
			this.UpdateVFOSource();
			if (refreshSource)
			{
				try
				{
					this._frontendController.Open();
				}
				catch (Exception)
				{
				}
				if (this._builtinControllers.Contains(this._frontendController))
				{
					IConfigurationPanelProvider configurationPanelProvider = this._frontendController as IConfigurationPanelProvider;
					if (configurationPanelProvider != null && configurationPanelProvider.Gui != null)
					{
						this.ShowControllerPanel(configurationPanelProvider.Gui);
					}
				}
			}
			bool flag = this._frontendController is ITunableSource && ((ITunableSource)this._frontendController).CanTune;
			if (flag)
			{
				this.tuningStyleButton.Enabled = true;
			}
			else
			{
				this.frequencyShiftCheckBox.Checked = false;
				this.tuningStyleButton.Enabled = false;
				this._tuningStyle = TuningStyle.Free;
				this.UpdateTuningStyle();
			}
			this._tooltip.SetToolTip(this.configureSourceButton, "配置信号源");
			this.configureSourceButton.Enabled = true;
			this.frequencyShiftCheckBox.Enabled = flag;
			this.frequencyShiftNumericUpDown.Enabled = this.frequencyShiftCheckBox.Checked;
			this.sampleRateComboBox.Enabled = (this._frontendController is ISoundcardController);
			this.inputDeviceComboBox.Enabled = (this._frontendController is ISoundcardController);
			this.outputDeviceComboBox.Enabled = true;
			if (this._frontendController is ISpectrumProvider)
			{
				this._usableSpectrumRatio = ((ISpectrumProvider)this._frontendController).UsableSpectrumRatio;
			}
			else
			{
				this._usableSpectrumRatio = 0.9f;
			}
			if (this._frontendController is ISoundcardController)
			{
				string soundCardHint = ((ISoundcardController)this._frontendController).SoundCardHint;
				if (!string.IsNullOrEmpty(soundCardHint))
				{
					Regex regex = new Regex(soundCardHint, RegexOptions.IgnoreCase);
					for (int i = 0; i < this.inputDeviceComboBox.Items.Count; i++)
					{
						string input = this.inputDeviceComboBox.Items[i].ToString();
						if (regex.IsMatch(input))
						{
							this.inputDeviceComboBox.SelectedIndex = i;
							break;
						}
					}
				}
				AudioDevice audioDevice2 = (AudioDevice)this.inputDeviceComboBox.SelectedItem;
				if (audioDevice == null)
				{
					throw new ApplicationException("No audio recording device found.");
				}
				double num;
				if (refreshSource && !this._initializing)
				{
					num = ((ISoundcardController)this._frontendController).SampleRateHint;
					this.sampleRateComboBox.Text = MainForm.FormatSampleRate(num);
				}
				else
				{
					num = MainForm.ParseSampleRate(this.sampleRateComboBox.Text);
					if (num <= 0.0)
					{
						num = 48000.0;
					}
				}
				this._streamControl.OpenSoundDevice(audioDevice2.Index, audioDevice.Index, num, (int)this.latencyNumericUpDown.Value);
			}
			else
			{
				this._streamControl.OpenPlugin(this._frontendController, audioDevice.Index, (int)this.latencyNumericUpDown.Value);
			}
			if (this.UseFFTSource)
			{
				this._usableSpectrumWidth = (this._frontendController as IFFTSource).DisplayBandwidth;
			}
			else
			{
				this._usableSpectrumWidth = (int)Math.Ceiling((double)this._usableSpectrumRatio * this._streamControl.SampleRate);
			}
			if (this._frontendController is IIQStreamController)
			{
				int num2 = (this._frontendController is IFrontendOffset) ? ((IFrontendOffset)this._frontendController).Offset : 0;
				this._ifOffset = (((((IIQStreamController)this._frontendController).Samplerate - (double)this._usableSpectrumWidth) * 0.5 >= (double)Math.Abs(num2)) ? num2 : 0);
			}
			else
			{
				this._ifOffset = 0;
			}
			switch (init)
			{
			case FrequencyInitType.Vfo:
				this.ResetFrequency(this.vfoFrequencyEdit.Frequency);
				break;
			case FrequencyInitType.Device:
				if (this._frontendController is ITunableSource)
				{
					this.ResetFrequency(((ITunableSource)this._frontendController).Frequency - this._ifOffset);
				}
				break;
			}
			this.NotifyPropertyChanged("IFOffset");
			this.NotifyPropertyChanged("TunableBandwidth");
		}

		public void RefreshSource(bool reload)
		{
			this.Open(reload);
		}

		private void Open(bool refreshSource)
		{
			bool flag = true;
			if (refreshSource)
			{
				string text = (string)this.iqSourceComboBox.SelectedItem;
				if (text != this._lastSourceName)
				{
					if (this._frontendController != null)
					{
						if (this._frontendController is IFloatingConfigDialogProvider)
						{
							((IFloatingConfigDialogProvider)this._frontendController).HideSettingGUI();
						}
						this._frontendController.Close();
						if (this._builtinControllers.Contains(this._frontendController) && this._frontendController is IConfigurationPanelProvider)
						{
							IConfigurationPanelProvider configurationPanelProvider = (IConfigurationPanelProvider)this._frontendController;
							if (configurationPanelProvider.Gui != null)
							{
								this.HideControllerPanel(configurationPanelProvider.Gui);
							}
						}
						this._frontendController = null;
					}
					this._lastSourceName = text;
					flag = false;
				}
			}
			if (this.SourceIsWaveFile)
			{
				this.OpenWaveSource(refreshSource);
			}
			else if (this.SourceIsSoundCard)
			{
				this.OpenSoundCardSource();
			}
			else
			{
				FrequencyInitType init = flag ? ((!(this._frontendController is IFFTSource) || (this._frontendController as IFFTSource).FFTEnabled) ? (this._changingSampleRate ? FrequencyInitType.Vfo : FrequencyInitType.None) : FrequencyInitType.None) : FrequencyInitType.Device;
				this.OpenFrontEndSource(refreshSource, init);
			}
			if (this.UseFFTSource)
			{
				this.fftResolutionComboBox.Enabled = false;
				this.fftWindowComboBox.Enabled = false;
				this.fftSpeedTrackBar.Enabled = false;
				this.sAttackTrackBar.Enabled = false;
				this.sDecayTrackBar.Enabled = false;
				this.wAttackTrackBar.Enabled = false;
				this.wDecayTrackBar.Enabled = false;
				this.spectrumAnalyzer.Attack = 0.25f;
				this.spectrumAnalyzer.Decay = 0.15f;
				this.waterfall.Attack = 0.95f;
				this.waterfall.Decay = 0.95f;
				this._fftAverageFPS = 50f;
				this._fftcorrectionFPS = 0;
				this._lastFFTTick = DateTime.Now;
			}
			else
			{
				this.fftResolutionComboBox.Enabled = true;
				this.fftWindowComboBox.Enabled = true;
				this.fftSpeedTrackBar.Enabled = true;
				this.sAttackTrackBar.Enabled = true;
				this.sDecayTrackBar.Enabled = true;
				this.wAttackTrackBar.Enabled = true;
				this.fftSpeedTrackBar_ValueChanged(null, null);
				this.sAttackTrackBar_ValueChanged(null, null);
				this.sDecayTrackBar_ValueChanged(null, null);
				this.wAttackTrackBar_ValueChanged(null, null);
				this.wDecayTrackBar.Enabled = true;
				this.wDecayTrackBar_ValueChanged(null, null);
			}
			if (this._streamControl.SampleRate > 0.0)
			{
				this._vfo.SampleRate = this._streamControl.SampleRate;
				this._vfo.DecimationStageCount = this._streamControl.DecimationStageCount;
				this.spectrumAnalyzer.SpectrumWidth = this._usableSpectrumWidth;
				this.waterfall.SpectrumWidth = this._usableSpectrumWidth;
				this.UpdateFilterBandwidth();
			}
			if (refreshSource)
			{
				this.fftZoomTrackBar.Value = 0;
				this.fftZoomTrackBar_ValueChanged(null, null);
			}
			this._frequencySet = 0L;
			this.InitFFTBuffers();
			this.BuildFFTWindow();
			this.UpdateVfoFrequency();
			this._sharpControlProxy.Enabled = (this.SourceIsSoundCard || this.SourceIsWaveFile || this._builtinControllers.Contains(this._frontendController));
			this._iqBalancerProcessor.Engine.Enabled = (this.correctIQCheckBox.Checked && this._sharpControlProxy.Enabled);
			this.spectrumAnalyzer.EnableSNR = this._sharpControlProxy.Enabled;
			this._vfo.HookdEnabled = this._sharpControlProxy.Enabled;
			if (this._vfo.SampleRate > 0.0)
			{
				this._vfo.Init();
			}
			this._vfo.RdsReset();
		}

		private double GetAudioInputSampleRate()
		{
			return MainForm.ParseSampleRate(this.sampleRateComboBox.Text);
		}

		/// <summary>
		/// 按当前解调模式重算一次实际音频增益。
		/// AM 包络里的直流已经在 AmDetector 里扣掉，界面刻度可以原样当分贝用，
		/// 不再需要按模式做任何折算；切模式后仍要重算一次，
		/// 保证从 WFM 带过来的值在 AM 上立刻生效，不会沿用上一次的换算结果。
		/// </summary>
		private void ApplyAudioGainForCurrentDetector()
		{
			if (!this._audioGainPipelineReady)
			{
				return;
			}
			if (this.audioGainTrackBar == null || this._streamControl == null)
			{
				return;
			}
			int uiValue = this.audioGainTrackBar.Value;
			this._streamControl.AudioGain = (float)uiValue;
			if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
			{
				DetectorType gainDetector = (this._vfo == null) ? DetectorType.WFM : this._vfo.DetectorType;
				this._accessibilityAnnouncer.Diag("AUDIO GAIN ui=" + uiValue + " applied=" + uiValue + " scale=" + (this._streamControl.ScaleOutput ? "1" : "0") + " detector=" + gainDetector);
			}
		}

		private void audioGainTrackBar_ValueChanged(object sender, EventArgs e)
		{
			int uiValue = this.audioGainTrackBar.Value;
			this.ApplyAudioGainForCurrentDetector();
			this.RememberCurrentBandVolume();
			if (uiValue == this.audioGainTrackBar.Minimum)
			{
				this._vfo.Muted = true;
				this._tooltip.SetToolTip(this.audioGainTrackBar, "已静音");
			}
			else
			{
				this._vfo.Muted = false;
				this._tooltip.SetToolTip(this.audioGainTrackBar, uiValue + " 分贝");
			}
			this.UpdateMuteButton();
			this.NotifyPropertyChanged("AudioGain");
		}

		private void filterAudioCheckBox_CheckStateChanged(object sender, EventArgs e)
		{
			this._vfo.FilterAudio = this.filterAudioCheckBox.Checked;
			this.NotifyPropertyChanged("FilterAudio");
		}

		private void unityGainCheckBox_CheckStateChanged(object sender, EventArgs e)
		{
			this._streamControl.ScaleOutput = !this.unityGainCheckBox.Checked;
			this.audioGainTrackBar.Enabled = !this.unityGainCheckBox.Checked;
			this.NotifyPropertyChanged("UnityGain");
		}

		private void muteButton_Click(object sender, EventArgs e)
		{
			if (this._vfo.Muted && this.audioGainTrackBar.Value == this.audioGainTrackBar.Minimum)
			{
				this.audioGainTrackBar.Value = 30;
				this._vfo.Muted = false;
			}
			else
			{
				this._vfo.Muted = !this._vfo.Muted;
			}
			this.UpdateMuteButton();
		}

		private void UpdateMuteButton()
		{
			if (this._vfo.Muted)
			{
				this.muteButton.Image = Resources.audio_muted;
				this._tooltip.SetToolTip(this.muteButton, "取消静音");
				// P2：名称随状态切换，读屏念到的就是当前可执行的动作
				this.muteButton.AccessibleName = "取消静音";
			}
			else
			{
				this.muteButton.Image = Resources.audio_unmuted;
				this._tooltip.SetToolTip(this.muteButton, "静音");
				this.muteButton.AccessibleName = "静音";
			}
		}

		private void playStopButton_Click(object sender, EventArgs e)
		{
			try
			{
				if (this._streamControl.IsPlaying)
				{
					this.StopRadio();
				}
				else
				{
					this.StartRadio();
				}
			}
			catch (Exception ex)
			{
				this.StopRadio();
				MessageBox.Show(this, ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			}
		}

		/// <summary>
		/// Ctrl+Shift+空格：开始或停止接收，与播放按钮同一套动作。
		/// 多一步播报是必要的：按钮按下有图标变化，键盘按下什么也看不见。
		/// 启动失败时 StartRadio 自己会走 ReportStartFailure 播报，这里不重复。
		/// </summary>
		private void ToggleRadioForKeyboard()
		{
			if (this._streamControl != null && this._streamControl.IsPlaying)
			{
				this.StopRadio();
				if (this._accessibilityAnnouncer != null)
				{
					this._accessibilityAnnouncer.Diag("SHORTCUT RADIO action=stop");
					this._accessibilityAnnouncer.Announce("已停止接收", false);
				}
				return;
			}
			this.StartRadio();
			if (this._accessibilityAnnouncer != null)
			{
				bool playing = this._streamControl != null && this._streamControl.IsPlaying;
				this._accessibilityAnnouncer.Diag("SHORTCUT RADIO action=start playing=" + (playing ? "1" : "0"));
				if (playing)
				{
					this._accessibilityAnnouncer.Announce("已开始接收", false);
				}
			}
		}

		private void centerButton_Click(object sender, EventArgs e)
		{
			int num = (int)(this._tuningStyle = (TuningStyle)((int)(this._tuningStyle + 1) % 3));
			this.UpdateTuningStyle();
		}

		private void UpdateTuningStyle()
		{
			this.tuningStyleButton.Enabled = !this._tuningStyleFreezed;
			switch (this._tuningStyle)
			{
			case TuningStyle.Free:
				this.tuningStyleButton.Image = Resources.free_tuning;
				this._tooltip.SetToolTip(this.tuningStyleButton, "自由调谐");
				// P2：名称带上当前状态，读屏听到的是"这是什么 + 现在是什么"
				this.tuningStyleButton.AccessibleName = "调谐方式，自由调谐";
				break;
			case TuningStyle.Sticky:
				this.tuningStyleButton.Image = Resources.sticky;
				this._tooltip.SetToolTip(this.tuningStyleButton, "粘滞调谐");
				this.tuningStyleButton.AccessibleName = "调谐方式，粘滞调谐";
				break;
			case TuningStyle.Center:
				this.tuningStyleButton.Image = Resources.center_24;
				this._tooltip.SetToolTip(this.tuningStyleButton, "居中调谐");
				this.tuningStyleButton.AccessibleName = "调谐方式，居中调谐";
				if (this.SourceIsTunable)
				{
					this.ResetFrequency(this.Frequency);
				}
				this.waterfall.CenterZoom();
				this.spectrumAnalyzer.CenterZoom();
				break;
			}
			this.NotifyPropertyChanged("TuningStyle");
		}

		private void UpdateVfoFrequency()
		{
			if (this.UseFFTSource && this._frontendController is IVFOSource)
			{
				IVFOSource iVFOSource = this._frontendController as IVFOSource;
				iVFOSource.VFOFrequency = this.vfoFrequencyEdit.Frequency - this._frequencyShift;
				this._vfo.Frequency = 0;
			}
			else
			{
				this._vfo.Frequency = (int)(this.vfoFrequencyEdit.Frequency - this._centerFrequency);
			}
		}

		private void vfoFrequencyEdit_FrequencyChanged(object sender, EventArgs e)
		{
			this.waterfall.Frequency = this.vfoFrequencyEdit.Frequency;
			this.spectrumAnalyzer.Frequency = this.vfoFrequencyEdit.Frequency;
			if (this._tuningStyle == TuningStyle.Center)
			{
				this.waterfall.CenterZoom();
				this.spectrumAnalyzer.CenterZoom();
			}
			this.UpdateVfoFrequency();
			this._vfo.IFOffset = -this._ifOffset;
			if (this._vfo.DetectorType == DetectorType.WFM)
			{
				this._vfo.RdsReset();
			}
			else
			{
				this._vfo.CarrierLockerReset();
			}
			this.NotifyPropertyChanged("Frequency");
		}

		private void vfoFrequencyEdit_FrequencyChanging(object sender, FrequencyChangingEventArgs e)
		{
			if (!this._initializing)
			{
				long constrainedFrequency = this.ConstrainFrequencyForActiveBand(e.Frequency);
				if (constrainedFrequency != e.Frequency)
				{
					e.Frequency = constrainedFrequency;
					this._accessibilityAnnouncer.Announce("已超出波段范围，停在 " + MainForm.FormatFrequencyForBand(constrainedFrequency), false);
				}
				if (!this.SourceIsTunable)
				{
					float num = (float)this.spectrumAnalyzer.DisplayCenterFrequency - 0.5f * (float)this.spectrumAnalyzer.DisplayedBandwidth;
					float num2 = (float)this.spectrumAnalyzer.DisplayCenterFrequency + 0.5f * (float)this.spectrumAnalyzer.DisplayedBandwidth;
					if ((float)e.Frequency > num2)
					{
						e.Frequency = (long)num2;
					}
					else if ((float)e.Frequency < num)
					{
						e.Frequency = (long)num;
					}
				}
				else
				{
					e.Frequency = this.ApplyFrequencyBoundaries(e.Frequency, this.spectrumAnalyzer.DisplayedBandwidth / 2);
					long num3 = this._centerFrequency;
					switch (this._tuningStyle)
					{
					case TuningStyle.Center:
						if (!this._changingCenterSpot)
						{
							e.Accept = this.UpdateCenterFrequency(e.Frequency, false, true);
							num3 = e.Frequency;
						}
						break;
					case TuningStyle.Sticky:
						if (!this._changingStickySpot)
						{
							long num4 = e.Frequency - this.vfoFrequencyEdit.Frequency;
							num3 = this._centerFrequency + num4;
							e.Accept = this.UpdateCenterFrequency(num3, false, false);
						}
						break;
					case TuningStyle.Free:
					{
						float val = (float)this.spectrumAnalyzer.DisplayCenterFrequency - this._tuningLimit * (float)this.spectrumAnalyzer.DisplayedBandwidth;
						val = Math.Max(val, (float)this._centerFrequency - this._tuningLimit * (float)this._usableSpectrumWidth);
						float val2 = (float)this.spectrumAnalyzer.DisplayCenterFrequency + this._tuningLimit * (float)this.spectrumAnalyzer.DisplayedBandwidth;
						val2 = Math.Min(val2, (float)this._centerFrequency + this._tuningLimit * (float)this._usableSpectrumWidth);
						if (!((float)e.Frequency < val) && !((float)e.Frequency > val2))
						{
							break;
						}
						long num4 = e.Frequency - this.vfoFrequencyEdit.Frequency;
						num3 = this._centerFrequency + num4;
						e.Accept = this.UpdateCenterFrequency(num3, false, false);
						break;
					}
					}
					if (e.Accept && this._centerFrequency != num3)
					{
						e.Frequency = Math.Max(e.Frequency, 0L);
						this.fftZoomTrackBar.Value = 0;
						if (this._tuningStyle == TuningStyle.Center)
						{
							this._tuningStyle = TuningStyle.Free;
							this.UpdateTuningStyle();
						}
					}
				}
			}
		}

		public void SetFrequency(long frequency, bool onlyMoveCenterFrequency)
		{
			frequency = this.ConstrainFrequencyForActiveBand(frequency);
			if (onlyMoveCenterFrequency && this._tuningStyle == TuningStyle.Free)
			{
				long num = frequency - this.vfoFrequencyEdit.Frequency;
				this.UpdateCenterFrequency(this._centerFrequency + num, false, false);
			}
			this.vfoFrequencyEdit.Frequency = frequency;
		}

		private void SetCenterFrequency(long newCenterFreq)
		{
			this.UpdateCenterFrequency(newCenterFreq, true, true);
		}

		private void panview_FrequencyChanged(object sender, FrequencyEventArgs e)
		{
			this._changingStickySpot = (e.Source != FrequencyChangeSource.Scroll);
			this.vfoFrequencyEdit.Frequency = e.Frequency;
			this._changingStickySpot = false;
			if (this.vfoFrequencyEdit.Frequency != e.Frequency)
			{
				e.Cancel = true;
			}
		}

		private void panview_CenterFrequencyChanged(object sender, FrequencyEventArgs e)
		{
			if (!this.SourceIsTunable)
			{
				e.Cancel = true;
			}
			else
			{
				e.Cancel = !this.UpdateCenterFrequency(e.Frequency, true, false);
				e.Cancel |= (this._centerFrequency != e.Frequency);
			}
		}

		public void ResetFrequency(long frequency, long centerFrequency)
		{
			if (this._tuningStyle == TuningStyle.Center && this.SourceIsTunable)
			{
				frequency = Math.Max(frequency, (long)((float)this._usableSpectrumWidth * this._tuningLimit));
			}
			if (this.SourceIsTunable)
			{
				this._centerFrequency = centerFrequency;
				this.waterfall.CenterFrequency = centerFrequency;
				this.spectrumAnalyzer.CenterFrequency = centerFrequency;
				this.vfoFrequencyEdit.Frequency = frequency;
			}
			else
			{
				this._centerFrequency = centerFrequency;
				this.waterfall.Frequency = frequency;
				this.waterfall.CenterFrequency = centerFrequency;
				this.spectrumAnalyzer.Frequency = frequency;
				this.spectrumAnalyzer.CenterFrequency = centerFrequency;
				this.vfoFrequencyEdit.DisableFrequencyEvents = true;
				this.vfoFrequencyEdit.Frequency = frequency;
				this.vfoFrequencyEdit.DisableFrequencyEvents = false;
				this._vfo.Frequency = 0;
				this._vfo.IFOffset = -this._ifOffset;
			}
		}

		public void ResetFrequency(long frequency)
		{
			this.ResetFrequency(frequency, frequency);
		}

		private long ApplyFrequencyBoundaries(long frequency, long delta = 0L)
		{
			if (this.SourceIsTunable)
			{
				ITunableSource tunableSource = this._frontendController as ITunableSource;
				long num = tunableSource.MinimumTunableFrequency - delta + this._frequencyShift;
				long num2 = tunableSource.MaximumTunableFrequency + delta + this._frequencyShift;
				if (num < 0)
				{
					num = 0L;
				}
				if (num2 < 0)
				{
					num2 = 0L;
				}
				if (frequency < num)
				{
					frequency = num;
				}
				else if (frequency > num2)
				{
					frequency = num2;
				}
			}
			return frequency;
		}

		private bool UpdateCenterFrequency(long frequency, bool setVFO, bool centerZoom = true)
		{
			if (!this.SourceIsTunable)
			{
				return false;
			}
			frequency = this.ConstrainFrequencyForActiveBand(frequency);
			frequency = this.ApplyFrequencyBoundaries(frequency, 0L);
			frequency = Math.Max(frequency, (long)((float)this._usableSpectrumWidth * this._tuningLimit));
			this.waterfall.CenterFrequency = frequency;
			this.spectrumAnalyzer.CenterFrequency = frequency;
			long num = frequency - this._centerFrequency;
			Interlocked.Exchange(ref this._centerFrequency, frequency);
			if (setVFO)
			{
				this._changingStickySpot = (this._tuningStyle == TuningStyle.Sticky);
				this._changingCenterSpot = (this._tuningStyle == TuningStyle.Center);
				this.vfoFrequencyEdit.Frequency += num;
				this._changingStickySpot = false;
				this._changingCenterSpot = false;
			}
			if (this._vfo.DetectorType == DetectorType.WFM)
			{
				this._vfo.RdsReset();
			}
			else
			{
				this._vfo.CarrierLockerReset();
			}
			if (centerZoom)
			{
				this.waterfall.CenterZoom();
				this.spectrumAnalyzer.CenterZoom();
			}
			this.NotifyPropertyChanged("CenterFrequency");
			return true;
		}

		private void UpdateTunableBandwidth()
		{
			this.ResetFrequency(this.vfoFrequencyEdit.Frequency);
			this.NotifyPropertyChanged("TuningLimit");
			this.NotifyPropertyChanged("TunableBandwidth");
		}

		private void TuneThreadProc(object state)
		{
			while (!this._terminated)
			{
				long num = Interlocked.Read(ref this._centerFrequency) + this._ifOffset;
				long num2 = Interlocked.Read(ref this._frequencyShift);
				long num3 = num - num2;
				// PPM 校正只改这一个数：_centerFrequency 不动，所以显示频率、
				// 频谱刻度、VFO 偏移、抄收记录全部留在真频率上。
				num3 = this.ApplyPpmCorrection(num3);
				IFrontendController frontendController = this._frontendController;
				ITunableSource tunableSource = frontendController as ITunableSource;
				if (tunableSource != null && this._frequencySet != num3)
				{
					try
					{
						tunableSource.Frequency = num3;
						this._frequencySet = num3;
					}
					catch
					{
					}
				}
				Thread.Sleep(1);
			}
		}

		private void filterBandwidthNumericUpDown_ValueChanged(object sender, EventArgs e)
		{
			if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("BANDWIDTH VALUE ui=" + this.filterBandwidthNumericUpDown.Value + " mode=" + this._vfo.DetectorType + " init=" + (this._initializing ? "1" : "0") + " applying=" + (this._applyingModeState ? "1" : "0") + " user=" + (this._bandwidthUserAdjusted ? "1" : "0"));
			}
			if (this._suppressBandwidthSync)
			{
				// 上限收紧引发的自动钳位，不是真实带宽变更；目标值由 SetModeState 写入。
				return;
			}
			int requestedBandwidth = (int)this.filterBandwidthNumericUpDown.Value;
			int constrainedBandwidth = this.ConstrainBandwidthForActiveBand(requestedBandwidth);
			if (constrainedBandwidth != requestedBandwidth)
			{
				this.filterBandwidthNumericUpDown.SetBandwidth(constrainedBandwidth);
				return;
			}
			this.ApplyBandwidthToViews();
			// 每调一次就刷新这一格：Ctrl+F2 念的、下次进这个波段恢复的、退出落盘的
			// 永远是同一份，不会出现“刚调完，念的还是旧值”。
			if (!this._initializing && !this._applyingModeState)
			{
				this.SaveCurrentBandState();
			}
		}

		/// <summary>
		/// 把控件当前带宽同步到 VFO / 瀑布 / 频谱，并通知无障碍层。
		/// 幂等：可在模式切换后强制调用一次，确保钳位被抑制时三者不会失步。
		/// </summary>
		private void ApplyBandwidthToViews()
		{
			int bandwidth = (int)this.filterBandwidthNumericUpDown.Value;
			this._vfo.Bandwidth = bandwidth;
			this.waterfall.FilterBandwidth = bandwidth;
			this.spectrumAnalyzer.FilterBandwidth = bandwidth;
			this.NotifyPropertyChanged("FilterBandwidth");
			this.UpdateBandwidthAccessibleDescription();
		}

		private void filterBandwidthNumericUpDown_UserInput(object sender, EventArgs e)
		{
			if (!this._initializing && !this._applyingModeState)
			{
				this._bandwidthUserAdjusted = true;
			}
		}

		private void UpdateBandwidthAccessibleDescription()
		{
			if (this.filterBandwidthNumericUpDown == null)
			{
				return;
			}
			this.filterBandwidthNumericUpDown.AccessibleDescription = "当前 " + MainForm.FormatBandwidth(this.FilterBandwidth) + "，用上下方向键调整";
		}

		/// <summary>
		/// 与带宽框对称：把当前阈值和开关状态写进无障碍描述，
		/// 屏幕阅读器聚焦该控件时能直接读到"当前多少、开没开"。
		/// </summary>
		private void UpdateSquelchAccessibleDescription()
		{
			if (this.squelchNumericUpDown == null)
			{
				return;
			}
			string state;
			if (this._vfo != null && !MainForm.SupportsSquelch(this._vfo.DetectorType))
			{
				state = "当前模式不支持静噪";
			}
			else
			{
				state = (this.useSquelchCheckBox != null && this.useSquelchCheckBox.Checked) ? "静噪已开启" : "静噪未开启";
			}
			this.squelchNumericUpDown.AccessibleDescription = "当前 " + (int)this.squelchNumericUpDown.Value + "，" + state + "，用上下方向键调整";
		}

		private void filterOrderNumericUpDown_ValueChanged(object sender, EventArgs e)
		{
			this._vfo.FilterOrder = (int)this.filterOrderNumericUpDown.Value;
			this.NotifyPropertyChanged("FilterOrder");
		}

		private void filterTypeComboBox_SelectedIndexChanged(object sender, EventArgs e)
		{
			this._vfo.WindowType = (WindowType)(this.filterTypeComboBox.SelectedIndex + 1);
			this.NotifyPropertyChanged("FilterType");
		}

		private void autoCorrectIQCheckBox_CheckStateChanged(object sender, EventArgs e)
		{
			this._iqBalancerProcessor.Engine.Enabled = (this.correctIQCheckBox.Checked && this._sharpControlProxy.Enabled);
			this.NotifyPropertyChanged("CorrectIQ");
		}

		private void UpdateFrequencyShift()
		{
			long num = 0L;
			if (this.frequencyShiftCheckBox.Checked)
			{
				num = (long)this.frequencyShiftNumericUpDown.Value;
			}
			long num2 = num - this._frequencyShift;
			this._frequencyShift = num;
			long frequency = Math.Max(this._usableSpectrumWidth / 2, this._centerFrequency + num2);
			this.UpdateCenterFrequency(frequency, false, false);
			if (Math.Abs(num2) > 10000)
			{
				long frequency2 = Math.Max(0L, this.vfoFrequencyEdit.Frequency + num2);
				this.SetFrequency(frequency2, false);
			}
			this.UpdateVfoFrequency();
		}

		private void frequencyShiftCheckBox_CheckStateChanged(object sender, EventArgs e)
		{
			this.frequencyShiftNumericUpDown.Enabled = this.frequencyShiftCheckBox.Checked;
			this.UpdateFrequencyShift();
			this.NotifyPropertyChanged("FrequencyShiftEnabled");
		}

		private void frequencyShiftNumericUpDown_ValueChanged(object sender, EventArgs e)
		{
			this.UpdateFrequencyShift();
			this.NotifyPropertyChanged("FrequencyShift");
		}

		private void modeRadioButton_CheckStateChanged(object sender, EventArgs e)
		{
			this.agcCheckBox.Enabled = (!this.wfmRadioButton.Checked && !this.rawRadioButton.Checked);
			this.agcDecayNumericUpDown.Enabled = this.agcCheckBox.Enabled;
			this.agcSlopeNumericUpDown.Enabled = this.agcCheckBox.Enabled;
			this.agcThresholdNumericUpDown.Enabled = this.agcCheckBox.Enabled;
			this.agcUseHangCheckBox.Enabled = this.agcCheckBox.Enabled;
			this.fmStereoCheckBox.Enabled = this.wfmRadioButton.Checked;
			this.useSquelchCheckBox.Enabled = (this.nfmRadioButton.Checked || this.amRadioButton.Checked);
			this.squelchNumericUpDown.Enabled = (this.useSquelchCheckBox.Enabled && this.useSquelchCheckBox.Checked);
			this.cwShiftNumericUpDown.Enabled = this.cwRadioButton.Checked;
			this._streamControl.ScaleOutput = !this.unityGainCheckBox.Checked;
			this.audioGainTrackBar.Enabled = !this.unityGainCheckBox.Checked;
			this.filterAudioCheckBox.Enabled = !this.rawRadioButton.Checked;
			this.lockCarrierCheckBox.Enabled = (this.dsbRadioButton.Checked || this.amRadioButton.Checked || this.usbRadioButton.Checked || this.lsbRadioButton.Checked);
			this.useAntiFadingCheckBox.Enabled = (this.lockCarrierCheckBox.Checked && this.lockCarrierCheckBox.Enabled && (this.amRadioButton.Checked || this.dsbRadioButton.Checked));
			this.spectrumAnalyzer.StatusText = string.Empty;
			// 先定这次切到哪个模式。单选按钮切换的瞬间会出现"一个都没选中"的中间态，
			// 这时必须直接返回：否则会把上一个模式的状态又应用一遍，还可能把旧带宽写进新模式，
			// 表现就是"切了模式，带宽还是上一个模式的"。
			DetectorType target;
			if (this.wfmRadioButton.Checked)
			{
				target = DetectorType.WFM;
			}
			else if (this.nfmRadioButton.Checked)
			{
				target = DetectorType.NFM;
			}
			else if (this.amRadioButton.Checked)
			{
				target = DetectorType.AM;
			}
			else if (this.lsbRadioButton.Checked)
			{
				target = DetectorType.LSB;
			}
			else if (this.usbRadioButton.Checked)
			{
				target = DetectorType.USB;
			}
			else if (this.dsbRadioButton.Checked)
			{
				target = DetectorType.DSB;
			}
			else if (this.cwRadioButton.Checked)
			{
				target = DetectorType.CW;
			}
			else if (this.rawRadioButton.Checked)
			{
				target = DetectorType.RAW;
			}
			else
			{
				return;
			}
			int contextBandIndex = -1;
			bool bandActivatedNow = false;
			if (!this._initializing)
			{
				contextBandIndex = this._bandStateApplicationIndex;
				if (contextBandIndex < 0)
				{
					bandActivatedNow = this.ActivateBandForCurrentFrequency();
					contextBandIndex = this._activeBandIndex;
				}
			}
			// 只推进版本号，让此前按别的模式排下的压实作废；本次的压实与播报不拿它当判据。
			// 原因：一次按键可能触发两次 CheckedChanged（单选按钮组先取消旧的、再选中新的），
			// 第二次会把版本号再推进一格，于是第一次排好的压实和播报全部作废——
			// 表现就是"切了模式既没有播报，带宽也没跟着变"。
			this._modeBandwidthVersion++;
			// 只保存"真正要离开"的那个模式的参数。在已进入的波段里保存到该波段自己的表；
			// 波段外仍沿用原来的按解调模式参数表。
			if (!this._initializing && this._vfo.DetectorType != target)
			{
				if (contextBandIndex >= 0)
				{
					if (this._bandStateApplicationIndex < 0)
					{
						// 只保存确实属于这个波段的实时参数。刚由频率识别出来的波段不算：
						// 那一刻屏幕上的参数属于上一个波段，写进来就是跨波段串值。
						if (!bandActivatedNow)
						{
							this.SaveBandModeState(contextBandIndex, this._vfo.DetectorType, this.GetModeState());
						}
					}
				}
				else
				{
					this._modeStates[this._vfo.DetectorType] = this.GetModeState();
				}
			}
			this._vfo.DetectorType = target;
			switch (target)
			{
			case DetectorType.LSB:
				this.waterfall.BandType = BandType.Lower;
				this.spectrumAnalyzer.BandType = BandType.Lower;
				this.waterfall.FilterOffset = -100;
				this.spectrumAnalyzer.FilterOffset = -100;
				break;
			case DetectorType.USB:
				this.waterfall.BandType = BandType.Upper;
				this.spectrumAnalyzer.BandType = BandType.Upper;
				this.waterfall.FilterOffset = 100;
				this.spectrumAnalyzer.FilterOffset = 100;
				break;
			default:
				this.waterfall.BandType = BandType.Center;
				this.spectrumAnalyzer.BandType = BandType.Center;
				this.waterfall.FilterOffset = 0;
				this.spectrumAnalyzer.FilterOffset = 0;
				break;
			}
			this._vfo.RdsReset();
			this.UpdateVFOSource();
			// 收紧上限会让当前宽带值被自动钳位，那是假变更；真正目标带宽紧接着由
			// SetModeState 写入，这里只屏蔽钳位向 VFO/瀑布/频谱的传播。
			bool suppressBandwidthSync = this._suppressBandwidthSync;
			this._suppressBandwidthSync = true;
			try
			{
				this.UpdateFilterBandwidth();
			}
			finally
			{
				this._suppressBandwidthSync = suppressBandwidthSync;
			}
			// 模式切换也会换一格，频偏可能跟着变；先记下来，播报时补一句。
			int ppmBeforeMode = this._ppmCorrection;
			int[] modeState = null;
			if (this._bandStateApplicationIndex >= 0)
			{
				modeState = MainForm.CloneModeState(this._bandStateApplicationState, target);
			}
			if (modeState == null && contextBandIndex >= 0)
			{
				modeState = this.GetBandModeState(contextBandIndex, target);
			}
			if (modeState == null)
			{
				if (!this._modeStates.TryGetValue(target, out modeState))
				{
					modeState = this.GetDefaultModeState(target);
				}
			}
			this.SetModeState(modeState);
			// 钳位被抑制后，若目标带宽恰好等于钳位值，ValueChanged 不会触发，
			// 这里显式同步一次，避免 VFO / 瀑布 / 频谱停留在上一个模式的带宽。
			this.ApplyBandwidthToViews();
			this._bandwidthUserAdjusted = false;
			// 同一轮消息里，滤波器的图形控件可能按旧带宽回写一次，把刚设好的值顶掉。
			// 这里在消息处理完之后再压实一次，保证切完就是该模式自己的带宽。
			int wantedBandwidth = this.ConstrainBandwidthForActiveBand(Math.Min(modeState[0], (int)this.filterBandwidthNumericUpDown.Maximum));
			if (this.IsHandleCreated && !this._suppressModeBandwidthEnforce)
			{
				this.BeginInvoke(new MethodInvoker(delegate
				{
					if (this._vfo.DetectorType == target
						&& (contextBandIndex < 0 || this._activeBandIndex == contextBandIndex))
					{
						this.EnforceModeBandwidth(target, wantedBandwidth);
					}
				}));
			}
			// 键盘切换的播报排在压实之后：BeginInvoke 先进先出，念出去的就是最终生效值。
			if (this._deferModeAnnounce && !this._initializing && this.IsHandleCreated)
			{
				this._deferModeAnnounce = false;
				bool announceChanged = this._deferModeAnnounceChanged;
				DetectorType announceMode = target;
				this.BeginInvoke(new MethodInvoker(delegate
				{
					// 只认"现在还是不是这次切到的模式"。版本号会被第二次 CheckedChanged 推进，
					// 用它当判据会让这次切换一声不响。
					if (this._vfo.DetectorType == announceMode)
					{
						this._accessibilityAnnouncer.Announce(
							this.AppendPpmChangeText(this.BuildModeSwitchText(announceChanged), ppmBeforeMode), false);
					}
				}));
			}
			if (contextBandIndex >= 0)
			{
				this.SaveBandModeState(contextBandIndex, target, this.GetModeState());
			}
			this.ApplyAudioGainForCurrentDetector();
			this.NotifyPropertyChanged("DetectorType");
			// 配置落盘从同步路径移出：先完成切换和播报，再把最终模式写回配置。
			// 关闭时 MainForm_Closing 仍会同步保存一次。
			if (!this._initializing)
			{
				this.QueueDetectorTypeSave();
			}
		}

		private void QueueDetectorTypeSave()
		{
			if (this._detectorTypeSaveQueued)
			{
				return;
			}
			this._detectorTypeSaveQueued = true;
			if (this.IsHandleCreated)
			{
				this.BeginInvoke(new MethodInvoker(this.SaveDetectorTypeAfterModeChange));
			}
			else
			{
				this.SaveDetectorTypeAfterModeChange();
			}
		}

		private void SaveDetectorTypeAfterModeChange()
		{
			this._detectorTypeSaveQueued = false;
			try
			{
				if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("MODE SAVE detector=" + this._vfo.DetectorType + " freq=" + this.Frequency + " band=" + this._activeBandIndex);
				}
				Utils.SaveSetting("detectorType", (int)this._vfo.DetectorType);
			}
			catch (Exception)
			{
				// 写配置失败不能影响已经生效的模式。
			}
		}

		private void UpdateVFOSource()
		{
			if (this.UseFFTSource && this._frontendController is IVFOSource)
			{
				StreamControl.ReducedBandwidth = true;
				IVFOSource iVFOSource = this._frontendController as IVFOSource;
				int num = iVFOSource.VFOMinIQDecimation + StreamControl.GetDecimationStageCount(iVFOSource.VFOMaxSampleRate / (double)(1 << iVFOSource.VFOMinIQDecimation), this._vfo.DetectorType);
				StreamControl.ReducedBandwidth = (this._vfo.DetectorType != DetectorType.WFM);
				if (iVFOSource.VFODecimation != num)
				{
					bool isPlaying = this.IsPlaying;
					if (isPlaying)
					{
						this.StopRadio();
					}
					iVFOSource.VFODecimation = num;
					this._vfo.DecimationStageCount = iVFOSource.VFOMinIQDecimation + StreamControl.GetDecimationStageCount(iVFOSource.VFOMaxSampleRate / (double)(1 << iVFOSource.VFOMinIQDecimation), DetectorType.AM) - iVFOSource.VFODecimation;
					this._vfo.SampleRate = iVFOSource.VFOMaxSampleRate / (double)(1 << iVFOSource.VFODecimation);
					if (isPlaying)
					{
						this.StartRadio();
					}
				}
			}
			else
			{
				StreamControl.ReducedBandwidth = false;
			}
		}

		private void UpdateFilterBandwidth()
		{
			int modeMinimum;
			int modeMaximum;
			MainForm.GetModeBandwidthRange(this._vfo.DetectorType, out modeMinimum, out modeMaximum);
			switch (this._vfo.DetectorType)
			{
			case DetectorType.WFM:
				this.filterBandwidthNumericUpDown.Maximum = ((this._streamControl.SampleRate == 0.0) ? 250000 : ((int)Math.Min(this._streamControl.SampleRate, 250000.0)));
				break;
			case DetectorType.NFM:
			case DetectorType.AM:
			case DetectorType.DSB:
			case DetectorType.CW:
			case DetectorType.RAW:
				this.filterBandwidthNumericUpDown.Maximum = ((this._streamControl.AudioSampleRate == 0.0) ? this._minOutputSampleRate : ((int)Math.Min(this._streamControl.AudioSampleRate, (double)this._minOutputSampleRate)));
				break;
			case DetectorType.LSB:
			case DetectorType.USB:
				this.filterBandwidthNumericUpDown.Maximum = ((this._streamControl.AudioSampleRate == 0.0) ? (this._minOutputSampleRate / 2) : ((int)Math.Min(this._streamControl.AudioSampleRate, (double)this._minOutputSampleRate) / 2));
				break;
			}
			// 上下限收进本模式的合法区间。改值会触发 ValueChanged，这里先挡住，
			// 真正的目标值由随后的 SetModeState 写入。
			bool suppressBandwidthSync = this._suppressBandwidthSync;
			this._suppressBandwidthSync = true;
			try
			{
				if (this.filterBandwidthNumericUpDown.Maximum > modeMaximum)
				{
					this.filterBandwidthNumericUpDown.Maximum = modeMaximum;
				}
				this.filterBandwidthNumericUpDown.Minimum = modeMinimum;
				if (this.filterBandwidthNumericUpDown.Maximum < modeMinimum)
				{
					this.filterBandwidthNumericUpDown.Maximum = modeMinimum;
				}
			}
			finally
			{
				this._suppressBandwidthSync = suppressBandwidthSync;
			}
		}

		private void fmStereoCheckBox_CheckedChanged(object sender, EventArgs e)
		{
			this._vfo.FmStereo = this.fmStereoCheckBox.Checked;
			this.NotifyPropertyChanged("FmStereo");
		}

		private void cwShiftNumericUpDown_ValueChanged(object sender, EventArgs e)
		{
			if (this._vfo == null)
			{
				return;
			}
			int raw = (int)this.cwShiftNumericUpDown.Value;
			int normalized = MainForm.NormalizeCwTone(raw);
			if (normalized != raw)
			{
				// 0 落在死区里：音频带通会退化成全零系数，或 BFO 停在零频让信号变成直流，
				// 两条都是静音且界面上看不出原因。写回合法值会再触发一次本方法，
				// 而 NormalizeCwTone 是幂等的，第二次进来 raw 已经合法，走下面的正常路径。
				this.cwShiftNumericUpDown.Value = normalized;
				return;
			}
			this._vfo.CWToneShift = normalized;
			this.NotifyPropertyChanged("CWShift");
		}

		private void squelchNumericUpDown_ValueChanged(object sender, EventArgs e)
		{
			if (!this._configuringSquelch)
			{
				this._vfo.SquelchThreshold = (int)this.squelchNumericUpDown.Value;
				this.NotifyPropertyChanged("SquelchThreshold");
			}
			this.UpdateSquelchAccessibleDescription();
		}

		private void useSquelchCheckBox_CheckedChanged(object sender, EventArgs e)
		{
			if (!this._configuringSquelch)
			{
				bool supported = this._vfo != null && MainForm.SupportsSquelch(this._vfo.DetectorType);
				this.squelchNumericUpDown.Enabled = supported && this.useSquelchCheckBox.Checked;
				if (supported && this.useSquelchCheckBox.Checked)
				{
					this._vfo.SquelchThreshold = (int)this.squelchNumericUpDown.Value;
				}
				else
				{
					this._vfo.SquelchThreshold = 0;
				}
				this.NotifyPropertyChanged("SquelchEnabled");
			}
			this.UpdateSquelchAccessibleDescription();
		}

		/// <summary>
		/// 把界面上显示的小数写法换回阿拉伯数字：「12点五 千赫」→「12.5 千赫」。
		/// 1.8.59 起显示文本里的小数改成了汉字逐位（读屏念得准），反过来要读回数值的地方
		/// （步进下拉、带宽输入、采样率）都得先过这一道；不认这一种写法，
		/// 1.8.59 首测步进「12点五 千赫」就被读成 0，瀑布对齐网格除以零弹窗。
		/// 只换「点」后紧挨着的一串汉字数字（零到九），其余字符原样保留。
		/// </summary>
		internal static string NormalizeDecimalPointText(string text)
		{
			if (string.IsNullOrEmpty(text) || text.IndexOf('点') < 0)
			{
				return text;
			}
			StringBuilder builder = new StringBuilder(text.Length);
			bool afterPoint = false;
			for (int i = 0; i < text.Length; i++)
			{
				char c = text[i];
				if (c == '点')
				{
					builder.Append('.');
					afterPoint = true;
					continue;
				}
				if (afterPoint)
				{
					int digit = "零一二三四五六七八九".IndexOf(c);
					if (digit >= 0)
					{
						builder.Append((char)('0' + digit));
						continue;
					}
					afterPoint = false;
				}
				builder.Append(c);
			}
			return builder.ToString();
		}

		private static int ParseStepSize(string s)
		{
			int result = 0;
			if (string.IsNullOrEmpty(s))
			{
				return 0;
			}
			Match match = Regex.Match(MainForm.NormalizeDecimalPointText(s).Trim(), "^([0-9]+(?:\\.[0-9]+)?)\\s*(赫兹|赫|千赫兹|千赫|兆赫兹|兆赫|吉赫兹|吉赫|Hz|kHz|MHz|GHz)$", RegexOptions.IgnoreCase);
			if (match.Success)
			{
				long multiplier;
				switch (match.Groups[2].Value.ToLowerInvariant())
				{
				case "赫兹":
				case "赫":
				case "hz":
					multiplier = 1L;
					break;
				case "千赫兹":
				case "千赫":
				case "khz":
					multiplier = 1000L;
					break;
				case "兆赫兹":
				case "兆赫":
				case "mhz":
					multiplier = 1000000L;
					break;
				case "吉赫兹":
				case "吉赫":
				case "ghz":
					multiplier = 1000000000L;
					break;
				default:
					return 0;
				}
				result = (int)Math.Round(double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * (double)multiplier);
			}
			return result;
		}

		private static bool TryParseBandwidthInput(string text, out int hertz)
		{
			hertz = MainForm.ParseStepSize(text);
			if (hertz > 0)
			{
				return true;
			}
			if (string.IsNullOrEmpty(text))
			{
				return false;
			}
			double rawValue;
			if (!double.TryParse(MainForm.NormalizeDecimalPointText(text).Trim(), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out rawValue))
			{
				return false;
			}
			hertz = (int)Math.Round(rawValue);
			return hertz >= 0;
		}

		private bool SetStepSize(int stepSize)
		{
			for (int i = 0; i < this.stepSizeComboBox.Items.Count; i++)
			{
				int num = MainForm.ParseStepSize(this.stepSizeComboBox.Items[i].ToString());
				if (stepSize == num)
				{
					if (this.stepSizeComboBox.SelectedIndex == i)
					{
						this.stepSizeComboBox_SelectedIndexChanged(null, null);
					}
					else
					{
						this.stepSizeComboBox.SelectedIndex = i;
					}
					return true;
				}
			}
			return false;
		}

		private void stepSizeComboBox_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (!this._configuringSnap)
			{
				int num = MainForm.ParseStepSize(this.stepSizeComboBox.Text);
				// 对齐网格要拿步进取整，步进为 0 就是除以零。1.8.59 首测就栽在这：
				// 下拉文本改成汉字小数（「12点五 千赫」）后旧解析读成了 0，对齐网格却照样打开，
				// 鼠标一划过瀑布就弹「尝试除以零」。所以先认 num > 0，认不出来就不许开对齐网格。
				bool snap = this.snapFrequencyCheckBox.Checked && num > 0;
				this.waterfall.UseSnap = snap;
				this.spectrumAnalyzer.UseSnap = snap;
				// 步进没变但两个视图还没拿到步进（旧值 0）时也要补写进去，不能只看 _stepSize。
				if (num > 0 && (num != this._stepSize || this.waterfall.StepSize != num || this.spectrumAnalyzer.StepSize != num))
				{
					this.waterfall.StepSize = num;
					this.spectrumAnalyzer.StepSize = num;
					if (snap && this.SourceIsTunable && !this._applyingModeState)
					{
						long frequency = (this._centerFrequency + num / 2) / num * num;
						this.UpdateCenterFrequency(frequency, false, false);
						long num2 = (this.vfoFrequencyEdit.Frequency + num / 2) / num * num;
						if (this.vfoFrequencyEdit.Frequency != num2)
						{
							this.vfoFrequencyEdit.Frequency = num2;
						}
					}
					this._stepSize = num;
					if (sender == this.snapFrequencyCheckBox)
					{
						this.NotifyPropertyChanged("SnapToGrid");
					}
					this.NotifyPropertyChanged("StepSize");
				}
			}
			// 放在 if 外面：加载配置时 _configuringSnap 为真，这里也要同步精度。
			this.ApplySpeechFrequencyResolution();
		}

		private void panview_BandwidthChanged(object sender, BandwidthEventArgs e)
		{
			if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("BANDWIDTH PANVIEW requested=" + e.Bandwidth + " mode=" + this._vfo.DetectorType + " init=" + (this._initializing ? "1" : "0") + " applying=" + (this._applyingModeState ? "1" : "0"));
			}
			if (!this._initializing && !this._applyingModeState)
			{
				this._bandwidthUserAdjusted = true;
			}
			e.Bandwidth = this.ConstrainBandwidthForActiveBand(e.Bandwidth);
			if ((decimal)e.Bandwidth < this.filterBandwidthNumericUpDown.Minimum)
			{
				e.Bandwidth = (int)this.filterBandwidthNumericUpDown.Minimum;
			}
			else if ((decimal)e.Bandwidth > this.filterBandwidthNumericUpDown.Maximum)
			{
				e.Bandwidth = (int)this.filterBandwidthNumericUpDown.Maximum;
			}
			this.filterBandwidthNumericUpDown.SetBandwidth(e.Bandwidth);
		}

		private void frontendGuiButton_Click(object sender, EventArgs e)
		{
			if (this.SourceIsWaveFile)
			{
				if (this._streamControl.IsPlaying)
				{
					this.StopRadio();
				}
				try
				{
					this.Open(true);
				}
				catch (Exception ex)
				{
					MessageBox.Show(ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Hand);
				}
			}
			else if (this.SourceIsFrontEnd)
			{
				if (this._frontendController is IConfigurationPanelProvider)
				{
					if (this.scrollPanel.Visible && this.sourceCollapsiblePanel.PanelState == PanelStateOptions.Expanded)
					{
						this.sourceCollapsiblePanel.PanelState = PanelStateOptions.Collapsed;
					}
					else
					{
						this.scrollPanel.Visible = true;
						this.menuSpacerPanel.Visible = true;
						this.rightTableLayoutPanel.Visible = true;
						this.sourceCollapsiblePanel.PanelState = PanelStateOptions.Expanded;
					}
					this.scrollPanel.ScrollControlIntoView(this.sourceCollapsiblePanel);
				}
				else if (this._frontendController is IFloatingConfigDialogProvider)
				{
					((IFloatingConfigDialogProvider)this._frontendController).ShowSettingGUI(this);
				}
			}
		}

		private int[] GetModeState()
		{
			bool squelchSupported = this._vfo != null && MainForm.SupportsSquelch(this._vfo.DetectorType);
			return new int[MainForm.FavoriteStateLength]
			{
				this.FilterBandwidth,
				this.FilterOrder,
				(int)this.FilterType,
				squelchSupported ? this.SquelchThreshold : 0,
				(squelchSupported && this.SquelchEnabled) ? 1 : 0,
				this.CWShift,
				this.SnapToGrid ? 1 : 0,
				this.stepSizeComboBox.SelectedIndex,
				this.unityGainCheckBox.Checked ? 1 : 0,
				this.agcCheckBox.Checked ? 1 : 0,
				this.lockCarrierCheckBox.Checked ? 1 : 0,
				this.useAntiFadingCheckBox.Checked ? 1 : 0,
				this.fmStereoCheckBox.Checked ? 1 : 0,
				this.filterAudioCheckBox.Checked ? 1 : 0,
				this.AgcThreshold,
				this.AgcDecay,
				this.AgcSlope,
				this.agcUseHangCheckBox.Checked ? 1 : 0,
				this._ppmCorrection
			};
		}

		private void SetModeState(int[] state)
		{
			if (state == null)
			{
				return;
			}
			// state[0..17] 是裸下标，和 FavoriteStateLength 之间没有编译期绑定。
			// 现有调用点都先过 NormalizeModeState 或 ParseFavoriteState，这里只兜半条数组，
			// 免得越界抛异常把整次恢复打断，而且只在诊断日志里留一行。
			if (state.Length < 18)
			{
				if (this._accessibilityAnnouncer != null)
				{
					this._accessibilityAnnouncer.Diag("MODE STATE short len=" + state.Length);
				}
				return;
			}
			this._applyingModeState = true;
			try
			{
				bool squelchSupported = this._vfo != null && MainForm.SupportsSquelch(this._vfo.DetectorType);
				this.FilterBandwidth = Math.Min(state[0], (int)this.filterBandwidthNumericUpDown.Maximum);
				this.FilterOrder = state[1];
				this.FilterType = (WindowType)state[2];
				this._configuringSquelch = true;
				this.SquelchThreshold = squelchSupported ? state[3] : 0;
				this.SquelchEnabled = squelchSupported && state[4] == 1;
				this._configuringSquelch = false;
				this.useSquelchCheckBox_CheckedChanged(null, null);
				this.CWShift = state[5];
				this._configuringSnap = true;
				this.SnapToGrid = (state[6] == 1);
				int stepIndex = Math.Min(this.stepSizeComboBox.Items.Count - 1, state[7]);
				this.stepSizeComboBox.SelectedIndex = Math.Max(-1, stepIndex);
				this._configuringSnap = false;
				this.stepSizeComboBox_SelectedIndexChanged(null, null);
				this.unityGainCheckBox.Checked = (state[8] == 1);
				this.unityGainCheckBox_CheckStateChanged(null, null);
				this.agcCheckBox.Checked = (state[9] == 1);
				this.agcCheckBox_CheckedChanged(null, null);
				this.lockCarrierCheckBox.Checked = (state[10] == 1);
				this.lockCarrierCheckBox_CheckedChanged(null, null);
				this.useAntiFadingCheckBox.Checked = (state[11] == 1);
				this.useAntiFadingCheckBox_CheckedChanged(null, null);
				this.fmStereoCheckBox.Checked = (state[12] == 1);
				this.fmStereoCheckBox_CheckedChanged(null, null);
				this.filterAudioCheckBox.Checked = (state[13] == 1);
				this.filterAudioCheckBox_CheckStateChanged(null, null);
				this.agcThresholdNumericUpDown.Value = MainForm.ClampControlValue(this.agcThresholdNumericUpDown, state[14]);
				this.agcThresholdNumericUpDown_ValueChanged(null, null);
				this.agcDecayNumericUpDown.Value = MainForm.ClampControlValue(this.agcDecayNumericUpDown, state[15]);
				this.agcDecayNumericUpDown_ValueChanged(null, null);
				this.agcSlopeNumericUpDown.Value = MainForm.ClampControlValue(this.agcSlopeNumericUpDown, state[16]);
				this.agcSlopeNumericUpDown_ValueChanged(null, null);
				this.agcUseHangCheckBox.Checked = (state[17] == 1);
				this.agcUseHangCheckBox_CheckedChanged(null, null);
				// 频偏跟着这一格一起恢复。这里只改字段、不播报也不写全局键：
				// 它是"恢复"，不是"用户刚设了一个新值"，调谐线程下一轮自然按新值下发。
				if (state.Length > 18)
				{
					this.RestorePpmCorrection(state[18]);
				}
			}
			finally
			{
				this._applyingModeState = false;
			}
		}

		/// <summary>
		/// 模式切换后的兜底：确认带宽停在目标模式自己的值上。
		/// 只有模式没再变、当前值确实偏离时才写一次，不会和用户手调打架。
		/// </summary>
		private void EnforceModeBandwidth(DetectorType mode, int wanted)
		{
			if (this._vfo == null || this._vfo.DetectorType != mode)
			{
				return;
			}
			int limit = (int)this.filterBandwidthNumericUpDown.Maximum;
			if (wanted > limit)
			{
				wanted = limit;
			}
			wanted = this.ConstrainBandwidthForActiveBand(wanted);
			if (this.FilterBandwidth != wanted)
			{
				bool applying = this._applyingModeState;
				this._applyingModeState = true;
				try
				{
					this.filterBandwidthNumericUpDown.SetBandwidth(wanted);
				}
				finally
				{
					this._applyingModeState = applying;
				}
			}
			// 压实改的是控件，格子不会被 ValueChanged 顺带刷新（那段被 _applyingModeState 挡住了）。
			// 压实完必须把最终值写回"这个波段这个模式"的格子：否则屏幕上已经是 150 千赫，
			// 格子里还留着 200 千赫，切走再切回来又变回 200，表现就是"参数没保存"。
			if (!this._initializing
				&& this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				this.SaveBandModeState(this._activeBandIndex, mode, this.GetModeState());
			}
		}

		private void RestoreCurrentModeBandwidth()
		{
			if (this._vfo == null)
			{
				return;
			}
			int[] state;
			if (this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				state = this.GetBandModeState(this._activeBandIndex, this._vfo.DetectorType);
			}
			else if (!this._modeStates.TryGetValue(this._vfo.DetectorType, out state))
			{
				state = null;
			}
			if (state != null && state.Length > 0)
			{
				if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("BANDWIDTH RESTORE mode=" + this._vfo.DetectorType + " wanted=" + state[0] + " uiBefore=" + this.filterBandwidthNumericUpDown.Value + " maxBefore=" + this.filterBandwidthNumericUpDown.Maximum);
				}
				this.UpdateFilterBandwidth();
				this.EnforceModeBandwidth(this._vfo.DetectorType, state[0]);
				if (this._accessibilityAnnouncer != null && this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("BANDWIDTH RESTORE_AFTER ui=" + this.filterBandwidthNumericUpDown.Value + " maxAfter=" + this.filterBandwidthNumericUpDown.Maximum);
				}
			}
		}

		private void lockCarrierCheckBox_CheckedChanged(object sender, EventArgs e)
		{
			this._vfo.LockCarrier = this.lockCarrierCheckBox.Checked;
			this.useAntiFadingCheckBox.Enabled = (this.lockCarrierCheckBox.Checked && this.lockCarrierCheckBox.Enabled && (this.amRadioButton.Checked || this.dsbRadioButton.Checked));
		}

		private void useAntiFadingCheckBox_CheckedChanged(object sender, EventArgs e)
		{
			this._vfo.UseAntiFading = this.useAntiFadingCheckBox.Checked;
		}

		private void agcCheckBox_CheckedChanged(object sender, EventArgs e)
		{
			this._vfo.UseAGC = this.agcCheckBox.Checked;
			this.agcThresholdNumericUpDown.Enabled = (this.agcCheckBox.Checked && this.agcCheckBox.Enabled);
			this.agcDecayNumericUpDown.Enabled = (this.agcCheckBox.Checked && this.agcCheckBox.Enabled);
			this.agcSlopeNumericUpDown.Enabled = (this.agcCheckBox.Checked && this.agcCheckBox.Enabled);
			this.agcUseHangCheckBox.Enabled = (this.agcCheckBox.Checked && this.agcCheckBox.Enabled);
			this.NotifyPropertyChanged("UseAgc");
		}

		private void agcUseHangCheckBox_CheckedChanged(object sender, EventArgs e)
		{
			this._vfo.AgcHang = this.agcUseHangCheckBox.Checked;
			this.NotifyPropertyChanged("UseHang");
		}

		private void agcDecayNumericUpDown_ValueChanged(object sender, EventArgs e)
		{
			this._vfo.AgcDecay = (float)(int)this.agcDecayNumericUpDown.Value;
			this.NotifyPropertyChanged("AgcDecay");
		}

		private void agcThresholdNumericUpDown_ValueChanged(object sender, EventArgs e)
		{
			this._vfo.AgcThreshold = (float)(int)this.agcThresholdNumericUpDown.Value;
			this.NotifyPropertyChanged("AgcThreshold");
		}

		private void agcSlopeNumericUpDown_ValueChanged(object sender, EventArgs e)
		{
			this._vfo.AgcSlope = (float)(int)this.agcSlopeNumericUpDown.Value;
			this.NotifyPropertyChanged("AgcSlope");
		}

		private void swapIQCheckBox_CheckedChanged(object sender, EventArgs e)
		{
			this._streamControl.SwapIQ = this.swapIQCheckBox.Checked;
			this.NotifyPropertyChanged("SwapIq");
		}

		private void viewComboBox_SelectedIndexChanged(object sender, EventArgs e)
		{
			bool flag = false;
			bool flag2 = false;
			if (this._streamControl.IsPlaying)
			{
				if (this.viewComboBox.SelectedIndex < 3 && !this.spectrumPanel.Visible)
				{
					flag = true;
				}
				else if (this.viewComboBox.SelectedIndex == 3 && this.spectrumPanel.Visible)
				{
					flag2 = true;
				}
			}
			switch (this.viewComboBox.SelectedIndex)
			{
			case 0:
				this.spectrumPanel.Visible = true;
				this.spectrumAnalyzer.Visible = true;
				this.waterfall.Visible = false;
				this.spectrumAnalyzer.Dock = DockStyle.Fill;
				this.spectrumSplitter.Visible = false;
				break;
			case 1:
				this.spectrumPanel.Visible = true;
				this.spectrumAnalyzer.Visible = false;
				this.waterfall.Visible = true;
				this.spectrumAnalyzer.Dock = DockStyle.Top;
				this.spectrumSplitter.Visible = false;
				break;
			case 2:
				this.spectrumPanel.Visible = true;
				this.spectrumAnalyzer.Visible = true;
				this.waterfall.Visible = true;
				this.spectrumAnalyzer.Dock = DockStyle.Top;
				this.spectrumSplitter.Visible = true;
				break;
			case 3:
				this.spectrumPanel.Visible = false;
				break;
			}
			if (!this.UseFFTSource)
			{
				if (flag)
				{
					this._fftStream.Open();
					ThreadPool.QueueUserWorkItem(this.ProcessFFT);
				}
				else if (flag2)
				{
					this._fftStream.Close();
					this._fftEvent.Set();
				}
			}
		}

		private void fftResolutionComboBox_SelectedIndexChanged(object sender, EventArgs e)
		{
			this._fftResolutionLock.AcquireWriterLock(300000);
			this._fftBins = int.Parse(this.fftResolutionComboBox.SelectedItem.ToString());
			this.InitFFTBuffers();
			this.BuildFFTWindow();
			this._fftResolutionLock.ReleaseWriterLock();
			this.NotifyPropertyChanged("FFTResolution");
		}

		private void spectrumStyleComboBox_SelectedIndexChanged(object sender, EventArgs e)
		{
			this.spectrumAnalyzer.SpectrumStyle = (SpectrumStyle)this.spectrumStyleComboBox.SelectedIndex;
			this.NotifyPropertyChanged("FFTSpectrumStyle");
		}

		private void fftWindowComboBox_SelectedIndexChanged(object sender, EventArgs e)
		{
			this._fftWindowType = (WindowType)this.fftWindowComboBox.SelectedIndex;
			this.BuildFFTWindow();
		}

		private void gradientButton_Click(object sender, EventArgs e)
		{
			ColorBlend gradient = GradientDialog.GetGradient(this.waterfall.GradientColorBlend);
			if (gradient != null && gradient.Positions.Length != 0)
			{
				this.waterfall.GradientColorBlend = gradient;
				this.spectrumAnalyzer.VerticalLinesGradient = gradient;
				Utils.SaveSetting("waterfall.gradient", MainForm.GradientToString(gradient.Colors));
				this.NotifyPropertyChanged("Gradient");
			}
		}

		private static string GradientToString(Color[] colors)
		{
			StringBuilder stringBuilder = new StringBuilder();
			for (int i = 0; i < colors.Length; i++)
			{
				stringBuilder.AppendFormat(",{0:X2}{1:X2}{2:X2}", colors[i].R, colors[i].G, colors[i].B);
			}
			return stringBuilder.ToString().Substring(1);
		}

		private void fftContrastTrackBar_Changed(object sender, EventArgs e)
		{
			this.waterfall.Contrast = this.fftContrastTrackBar.Value * 100 / (this.fftContrastTrackBar.Maximum - this.fftContrastTrackBar.Minimum);
			this.spectrumAnalyzer.Contrast = this.waterfall.Contrast;
			this.NotifyPropertyChanged("FFTContrast");
		}

		private void sAttackTrackBar_ValueChanged(object sender, EventArgs e)
		{
			this.spectrumAnalyzer.Attack = (float)this.sAttackTrackBar.Value / (float)this.sAttackTrackBar.Maximum;
			this.NotifyPropertyChanged("SAttack");
		}

		private void sDecayTrackBar_ValueChanged(object sender, EventArgs e)
		{
			this.spectrumAnalyzer.Decay = (float)this.sDecayTrackBar.Value / (float)this.sDecayTrackBar.Maximum;
			this.NotifyPropertyChanged("SDecay");
		}

		private void wAttackTrackBar_ValueChanged(object sender, EventArgs e)
		{
			this.waterfall.Attack = (float)this.wAttackTrackBar.Value / (float)this.wAttackTrackBar.Maximum;
			this.NotifyPropertyChanged("WAttack");
		}

		private void wDecayTrackBar_ValueChanged(object sender, EventArgs e)
		{
			this.waterfall.Decay = (float)this.wDecayTrackBar.Value / (float)this.wDecayTrackBar.Maximum;
			this.NotifyPropertyChanged("WDecay");
		}

		private void markPeaksCheckBox_CheckedChanged(object sender, EventArgs e)
		{
			this.spectrumAnalyzer.MarkPeaks = this.markPeaksCheckBox.Checked;
			this.NotifyPropertyChanged("MarkPeaks");
		}

		private void useTimestampCheckBox_CheckedChanged(object sender, EventArgs e)
		{
			this.waterfall.UseTimestamps = this.useTimestampsCheckBox.Checked;
			this.NotifyPropertyChanged("UseTimeMarkers");
		}

		private void fftSpeedTrackBar_ValueChanged(object sender, EventArgs e)
		{
			this._waterfallTimer.Interval = (int)(1.0 / (double)this.fftSpeedTrackBar.Value * 1000.0);
		}

		private void fftZoomTrackBar_ValueChanged(object sender, EventArgs e)
		{
			this.spectrumAnalyzer.Zoom = this.fftZoomTrackBar.Value * 100 / this.fftZoomTrackBar.Maximum;
			this.waterfall.Zoom = this.spectrumAnalyzer.Zoom;
			this.NotifyPropertyChanged("Zoom");
		}

		private void MainForm_Move(object sender, EventArgs e)
		{
			if (base.WindowState == FormWindowState.Normal)
			{
				this._lastLocation = base.Location;
			}
		}

		private void MainForm_Resize(object sender, EventArgs e)
		{
			if (base.WindowState == FormWindowState.Normal)
			{
				this._lastSize = base.Size;
			}
		}

		private int[] GetCollapsiblePanelStates()
		{
			List<int> list = new List<int>();
			for (SDRSharp.CollapsiblePanel.CollapsiblePanel nextPanel = this.sourceCollapsiblePanel; nextPanel != null; nextPanel = nextPanel.NextPanel)
			{
				list.Add((int)nextPanel.PanelState);
			}
			return list.ToArray();
		}

		private void fftOffsetTrackBar_Scroll(object sender, EventArgs e)
		{
			this.spectrumAnalyzer.DisplayOffset = -this.fftOffsetTrackBar.Value * 10;
			this.waterfall.DisplayOffset = this.spectrumAnalyzer.DisplayOffset;
			this.NotifyPropertyChanged("FFTOffset");
		}

		private void fftRangeTrackBar_Scroll(object sender, EventArgs e)
		{
			this.spectrumAnalyzer.DisplayRange = this.fftRangeTrackBar.Value * 10;
			this.waterfall.DisplayRange = this.spectrumAnalyzer.DisplayRange;
			this.NotifyPropertyChanged("FFTRange");
		}

		private void InitialiseSharpPlugins()
		{
			NameValueCollection nameValueCollection = (NameValueCollection)ConfigurationManager.GetSection("sharpPlugins");
			if (nameValueCollection == null)
			{
				MessageBox.Show("未找到 sharpPlugins 配置节，请检查 SDRSharp.exe.config。", "警告", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			}
			else
			{
				this._oldTopSplitterPosition = Utils.GetIntSetting("topSplitter", this._oldTopSplitterPosition);
				this._oldBottomSplitterPosition = Utils.GetIntSetting("bottomSplitter", this._oldBottomSplitterPosition);
				this._oldLeftSplitterPosition = Utils.GetIntSetting("leftSplitter", this._oldLeftSplitterPosition);
				this._oldRightSplitterPosition = Utils.GetIntSetting("rightSplitter", this._oldRightSplitterPosition);
				this.topSplitter.Visible = false;
				this.bottomSplitter.Visible = false;
				this.leftSplitter.Visible = false;
				this.rightSplitter.Visible = false;
				foreach (string key in nameValueCollection.Keys)
				{
					try
					{
						string fqtn = nameValueCollection[key];
						ISharpPlugin sharpPlugin = (ISharpPlugin)this.LoadExtension(fqtn);
						this._sharpPlugins.Add(key, sharpPlugin);
						sharpPlugin.Initialize(this._sharpControlProxy);
						if (sharpPlugin.Gui != null)
						{
							this.CreatePluginCollapsiblePanel(sharpPlugin);
						}
					}
					catch (Exception)
					{
					}
				}
				this.sourceCollapsiblePanel.PanelState = PanelStateOptions.Collapsed;
				int[] intArraySetting = Utils.GetIntArraySetting("collapsiblePanelStates", null);
				if (intArraySetting != null)
				{
					SDRSharp.CollapsiblePanel.CollapsiblePanel nextPanel = this.sourceCollapsiblePanel;
					for (int i = 0; i < intArraySetting.Length; i++)
					{
						if (nextPanel == null)
						{
							break;
						}
						nextPanel.PanelState = (PanelStateOptions)intArraySetting[i];
						nextPanel = nextPanel.NextPanel;
					}
				}
				else
				{
					this.sourceCollapsiblePanel.PanelState = PanelStateOptions.Expanded;
				}
			}
		}

		private void ShowControllerPanel(UserControl gui)
		{
			if (this.sourceTableLayoutPanel.Controls.Count == 1)
			{
				this.sourceCollapsiblePanel.Height = this._sourcePanelHeight + gui.Height;
				this.sourceTableLayoutPanel.Controls.Add(gui, 0, 1);
				gui.Dock = DockStyle.Fill;
			}
		}

		private void HideControllerPanel(UserControl gui)
		{
			if (this.sourceTableLayoutPanel.Controls.Count > 1)
			{
				this.sourceTableLayoutPanel.Controls.Remove(gui);
				this.sourceCollapsiblePanel.Height = this._sourcePanelHeight;
			}
		}

		private void CreatePluginCollapsiblePanel(ISharpPlugin plugin)
		{
			UserControl gui = plugin.Gui;
			if (gui != null)
			{
				SDRSharp.CollapsiblePanel.CollapsiblePanel collapsiblePanel = new SDRSharp.CollapsiblePanel.CollapsiblePanel();
				collapsiblePanel.PanelTitle = plugin.DisplayName + " *";
				collapsiblePanel.AutoHeight = true;
				collapsiblePanel.Content.Controls.Add(gui);
				collapsiblePanel.Height = gui.Height;
				collapsiblePanel.Width = this.fftCollapsiblePanel.Width;
				collapsiblePanel.PanelState = PanelStateOptions.Collapsed;
				gui.Dock = DockStyle.Fill;
				SDRSharp.CollapsiblePanel.CollapsiblePanel nextPanel = this.fftCollapsiblePanel;
				while (nextPanel.NextPanel != null)
				{
					nextPanel = nextPanel.NextPanel;
				}
				nextPanel.NextPanel = collapsiblePanel;
				this.controlPanel.Controls.Add(collapsiblePanel);
				// 插件面板同样支持键盘开合与状态播报。
				this.WireCollapsiblePanel(collapsiblePanel);
			}
		}

		public void RegisterFrontControl(UserControl c, PluginPosition position)
		{
			SizeType sizeType = c.Visible ? SizeType.Absolute : SizeType.AutoSize;
			SizeType sizeType2 = c.Visible ? SizeType.Percent : SizeType.AutoSize;
			switch (position)
			{
			case PluginPosition.Top:
				if (this.topPluginPanel.Controls.Count > 0)
				{
					this.topPluginPanel.ColumnCount++;
					this.topPluginPanel.ColumnStyles.Add(new ColumnStyle(sizeType, 4f));
					this.topPluginPanel.ColumnCount++;
					this.topPluginPanel.ColumnStyles.Add(new ColumnStyle(sizeType2, 100f));
				}
				else
				{
					this.topPluginPanel.ColumnStyles[0].SizeType = sizeType2;
				}
				this._oldTopSplitterPosition = Math.Max(this._oldTopSplitterPosition, c.Height);
				this.topPluginPanel.Controls.Add(c, this.topPluginPanel.ColumnCount - 1, 0);
				break;
			case PluginPosition.Bottom:
				if (this.bottomPluginPanel.Controls.Count > 0)
				{
					this.bottomPluginPanel.ColumnCount++;
					this.bottomPluginPanel.ColumnStyles.Add(new ColumnStyle(sizeType, 4f));
					this.bottomPluginPanel.ColumnCount++;
					this.bottomPluginPanel.ColumnStyles.Add(new ColumnStyle(sizeType2, 100f));
				}
				else
				{
					this.bottomPluginPanel.ColumnStyles[0].SizeType = sizeType2;
				}
				this._oldBottomSplitterPosition = Math.Max(this._oldBottomSplitterPosition, c.Height);
				this.bottomPluginPanel.Controls.Add(c, this.bottomPluginPanel.ColumnCount - 1, 0);
				break;
			case PluginPosition.Left:
				if (this.leftPluginPanel.Controls.Count > 0)
				{
					this.leftPluginPanel.RowCount++;
					this.leftPluginPanel.RowStyles.Add(new RowStyle(sizeType, 4f));
					this.leftPluginPanel.RowCount++;
					this.leftPluginPanel.RowStyles.Add(new RowStyle(sizeType2, 100f));
				}
				else
				{
					this.leftPluginPanel.RowStyles[0].SizeType = sizeType2;
				}
				this._oldLeftSplitterPosition = Math.Max(this._oldLeftSplitterPosition, c.Width);
				this.leftPluginPanel.Controls.Add(c, 0, this.leftPluginPanel.RowCount - 1);
				break;
			case PluginPosition.Right:
				if (this.rightPluginPanel.Controls.Count > 0)
				{
					this.rightPluginPanel.RowCount++;
					this.rightPluginPanel.RowStyles.Add(new RowStyle(sizeType, 4f));
					this.rightPluginPanel.RowCount++;
					this.rightPluginPanel.RowStyles.Add(new RowStyle(sizeType2, 100f));
				}
				else
				{
					this.rightPluginPanel.RowStyles[0].SizeType = sizeType2;
				}
				this._oldRightSplitterPosition = Math.Max(this._oldRightSplitterPosition, c.Width);
				this.rightPluginPanel.Controls.Add(c, 0, this.rightPluginPanel.RowCount - 1);
				break;
			}
			c.Margin = new Padding(0);
			c.Dock = DockStyle.Fill;
			c.VisibleChanged += this.plugin_VisibleChanged;
			this.plugin_VisibleChanged(c, null);
		}

		private void plugin_VisibleChanged(object sender, EventArgs e)
		{
			UserControl userControl = (UserControl)sender;
			TableLayoutPanel tableLayoutPanel = (TableLayoutPanel)userControl.Parent;
			int index = tableLayoutPanel.Controls.IndexOf(userControl) * 2;
			bool flag = tableLayoutPanel == this.leftPluginPanel || tableLayoutPanel == this.rightPluginPanel;
			if (userControl.Visible)
			{
				if (flag)
				{
					tableLayoutPanel.RowStyles[index].SizeType = SizeType.Percent;
				}
				else
				{
					tableLayoutPanel.ColumnStyles[index].SizeType = SizeType.Percent;
				}
			}
			else if (flag)
			{
				tableLayoutPanel.RowStyles[index].SizeType = SizeType.AutoSize;
			}
			else
			{
				tableLayoutPanel.ColumnStyles[index].SizeType = SizeType.AutoSize;
			}
			for (int i = 0; i < tableLayoutPanel.ColumnStyles.Count - 1; i += 2)
			{
				if (tableLayoutPanel.ColumnStyles[i].SizeType == SizeType.Percent)
				{
					SizeType sizeType = SizeType.AutoSize;
					int num = i + 2;
					while (num < tableLayoutPanel.ColumnStyles.Count)
					{
						if (tableLayoutPanel.ColumnStyles[num].SizeType != SizeType.Percent)
						{
							num += 2;
							continue;
						}
						sizeType = SizeType.Absolute;
						break;
					}
					tableLayoutPanel.ColumnStyles[i + 1].SizeType = sizeType;
				}
				else
				{
					tableLayoutPanel.ColumnStyles[i + 1].SizeType = SizeType.AutoSize;
				}
			}
			for (int j = 0; j < tableLayoutPanel.RowStyles.Count - 1; j += 2)
			{
				if (tableLayoutPanel.RowStyles[j].SizeType == SizeType.Percent)
				{
					SizeType sizeType2 = SizeType.AutoSize;
					int num2 = j + 2;
					while (num2 < tableLayoutPanel.RowStyles.Count)
					{
						if (tableLayoutPanel.RowStyles[num2].SizeType != SizeType.Percent)
						{
							num2 += 2;
							continue;
						}
						sizeType2 = SizeType.Absolute;
						break;
					}
					tableLayoutPanel.RowStyles[j + 1].SizeType = sizeType2;
				}
				else
				{
					tableLayoutPanel.RowStyles[j + 1].SizeType = SizeType.AutoSize;
				}
			}
			this.UpdatePluginPanel(tableLayoutPanel);
		}

		private void UpdatePluginPanel(TableLayoutPanel panel)
		{
			bool flag = true;
			int num = 0;
			while (num < panel.Controls.Count)
			{
				if (!((Control.ControlCollection)panel.Controls)[num].Visible)
				{
					num++;
					continue;
				}
				flag = false;
				break;
			}
			if (panel == this.topPluginPanel)
			{
				if (flag)
				{
					this.topSplitter.Visible = false;
					this.topSplitter.SplitPosition = 0;
				}
				else
				{
					this.topSplitter.Visible = true;
					this.topSplitter.SplitPosition = this._oldTopSplitterPosition;
				}
			}
			else if (panel == this.bottomPluginPanel)
			{
				if (flag)
				{
					this.bottomSplitter.Visible = false;
					this.bottomSplitter.SplitPosition = 0;
				}
				else
				{
					this.bottomSplitter.Visible = true;
					this.bottomSplitter.SplitPosition = this._oldBottomSplitterPosition;
				}
			}
			else if (panel == this.leftPluginPanel)
			{
				if (flag)
				{
					this.leftSplitter.Visible = false;
					this.leftSplitter.SplitPosition = 0;
				}
				else
				{
					this.leftSplitter.Visible = true;
					this.leftSplitter.SplitPosition = this._oldLeftSplitterPosition;
				}
			}
			else if (panel == this.rightPluginPanel)
			{
				if (flag)
				{
					this.rightSplitter.Visible = false;
					this.rightSplitter.SplitPosition = 0;
				}
				else
				{
					this.rightSplitter.Visible = true;
					this.rightSplitter.SplitPosition = this._oldRightSplitterPosition;
				}
			}
		}

		private void pluginSplitter_SplitterMoved(object sender, SplitterEventArgs e)
		{
			if (this.topSplitter.Visible)
			{
				this._oldTopSplitterPosition = this.topSplitter.SplitPosition;
			}
			if (this.bottomSplitter.Visible)
			{
				this._oldBottomSplitterPosition = this.bottomSplitter.SplitPosition;
			}
			if (this.leftSplitter.Visible)
			{
				this._oldLeftSplitterPosition = this.leftSplitter.SplitPosition;
			}
			if (this.rightSplitter.Visible)
			{
				this._oldRightSplitterPosition = this.rightSplitter.SplitPosition;
			}
		}

		private void ConnectSource()
		{
			if (this.SourceIsFrontEnd && this._frontendController is IConnectableSource)
			{
				IConnectableSource connectableSource = this._frontendController as IConnectableSource;
				if (!connectableSource.Connected)
				{
					connectableSource.Connect();
				}
			}
		}

		public void StartRadio()
		{
			this.playStopButton.Image = Resources.sdr_stop;
			this._tooltip.SetToolTip(this.playStopButton, "停止");
			// P2：按钮此刻的动作是"停止"，名称跟着走
			this.playStopButton.AccessibleName = "停止";
			try
			{
				this.ConnectSource();
				this.Open(false);
				this._streamControl.Play();
			}
			catch
			{
				try
				{
					this.ConnectSource();
					this.Open(true);
					this._streamControl.Play();
				}
				catch (Exception ex)
				{
					// 第二次也失败：不再往上抛。抛到 AppDomain 只会写 crash.txt 后静默退出。
					this.ReportStartFailure(ex);
					return;
				}
			}
			this._fftStream.Open();
			if (!this.UseFFTSource)
			{
				ThreadPool.QueueUserWorkItem(this.ProcessFFT);
			}
			this.sampleRateComboBox.Enabled = false;
			this.inputDeviceComboBox.Enabled = false;
			this.outputDeviceComboBox.Enabled = false;
			this.latencyNumericUpDown.Enabled = false;
			// 启动成功后按当前所在波段恢复音量。
			// 退出时 audioGain 存的是退出那个波段的值，
			// 与启动后所在波段不一定相同。
			this.RestoreBandVolumeForActiveBand();
			this.RestoreBandFrontendStateForActiveBand();
			this.NotifyPropertyChanged("StartRadio");
		}

		public void StopRadio()
		{
			this.playStopButton.Image = Resources.sdr_start;
			this._tooltip.SetToolTip(this.playStopButton, "开始");
			this.playStopButton.AccessibleName = "开始";
			this._streamControl.Stop();
			this._iqBalancerProcessor.Engine.Reset();
			this._fftStream.Close();
			if (!this.SourceIsWaveFile)
			{
				this.inputDeviceComboBox.Enabled = (this._frontendController == null || this._frontendController is ISoundcardController);
				this.sampleRateComboBox.Enabled = (this._frontendController == null || this._frontendController is ISoundcardController);
			}
			this.outputDeviceComboBox.Enabled = true;
			this.latencyNumericUpDown.Enabled = true;
			this._fftEvent.Set();
			while (this._fftIsRunning)
			{
			}
			// 流已经全关掉，此时才允许重入 PortAudio 换设备表（见 MainForm.A11yDevices.cs）。
			this.FlushPendingDeviceRefresh();
			this.NotifyPropertyChanged("StopRadio");
			GC.Collect();
		}

		public unsafe void GetSpectrumSnapshot(byte[] destArray)
		{
			this._fftResolutionLock.AcquireReaderLock(300000);
			float[] array = new float[destArray.Length];
			fixed (byte* dest = destArray)
			{
				float[] array2 = array;
				fixed (float* ptr = array2)
				{
					Fourier.SmoothMaxCopy(this._fftDisplayPtr, ptr, this._fftDisplaySize, array.Length, 1f, 0f);
					Fourier.ScaleFFT(ptr, dest, array.Length, -130f, 0f);
				}
			}
			this._fftResolutionLock.ReleaseReaderLock();
		}

		public unsafe void GetSpectrumSnapshot(float[] destArray, float scale = 1f, float offset = 0f)
		{
			this._fftResolutionLock.AcquireReaderLock(300000);
			fixed (float* dstPtr = destArray)
			{
				Fourier.SmoothMaxCopy(this._fftDisplayPtr, dstPtr, this._fftDisplaySize, destArray.Length, scale, offset);
			}
			this._fftResolutionLock.ReleaseReaderLock();
		}

		public void RegisterStreamHook(object streamHook, ProcessorType processorType)
		{
			this._hookManager.RegisterStreamHook(streamHook, processorType);
		}

		public void UnregisterStreamHook(object streamHook)
		{
			this._hookManager.UnregisterStreamHook(streamHook);
		}

		private void NotifyPropertyChanged(string property)
		{
			PropertyChangedEventHandler propertyChanged = this.PropertyChanged;
			if (propertyChanged != null)
			{
				this.PropertyChanged(this, new PropertyChangedEventArgs(property));
			}
		}

		private void waterfall_CustomPaint(object sender, CustomPaintEventArgs e)
		{
			CustomPaintEventHandler waterfallCustomPaint = this.WaterfallCustomPaint;
			if (waterfallCustomPaint != null)
			{
				waterfallCustomPaint(sender, e);
			}
		}

		private void spectrumAnalyzer_CustomPaint(object sender, CustomPaintEventArgs e)
		{
			CustomPaintEventHandler spectrumAnalyzerCustomPaint = this.SpectrumAnalyzerCustomPaint;
			if (spectrumAnalyzerCustomPaint != null)
			{
				spectrumAnalyzerCustomPaint(sender, e);
			}
		}

		private void spectrumAnalyzer_BackgroundCustomPaint(object sender, CustomPaintEventArgs e)
		{
			CustomPaintEventHandler spectrumAnalyzerBackgroundCustomPaint = this.SpectrumAnalyzerBackgroundCustomPaint;
			if (spectrumAnalyzerBackgroundCustomPaint != null)
			{
				spectrumAnalyzerBackgroundCustomPaint(sender, e);
			}
		}

		public void Perform()
		{
			this.spectrumAnalyzer.Perform();
			this.waterfall.Perform();
		}

		private void logoPictureBox_Click(object sender, EventArgs e)
		{
			Process.Start("http://airspy.com");
		}

		/// <summary>
		/// 带宽数值框在内部仍保存赫兹整数，只把可访问文本与编辑框显示改为标准单位。
		/// 这能避免原生 NumericUpDown 把裸值 200,000 直接暴露给读屏。
		/// </summary>
		private sealed class BandwidthNumericUpDown : NumericUpDown
		{
			private bool _updatingText;
			private bool _validating;

			/// <summary>
			/// 程序化写值（切模式、恢复设置、PanView 回写都要走这里）。
			/// 必须先清 UserEdit：UpdateEditText 用 Text 赋值会把 UserEdit 置 true，
			/// 此后 UpDownBase 每次读写 Value 都会先 ValidateEditText，从编辑框里的旧文本
			/// 解析出旧值并覆盖刚写入的新值；同时 set_Value 因为 UserEdit==true 会跳过
			/// UpdateEditText，文本永远停在旧值，形成自锁（200000 写入后被拉回 10000）。
			/// </summary>
			internal void SetBandwidth(int hertz)
			{
				this.UserEdit = false;
				this.Value = hertz;
			}

			protected override void UpdateEditText()
			{
				if (this._updatingText)
				{
					return;
				}
				this._updatingText = true;
				try
				{
					this.Text = MainForm.FormatBandwidth((int)Math.Round(this.Value));
				}
				finally
				{
					this._updatingText = false;
				}
			}

			protected override void ValidateEditText()
			{
				if (this._updatingText || this._validating)
				{
					return;
				}
				this._validating = true;
				try
				{
					int hertz;
					if (MainForm.TryParseBandwidthInput(this.Text, out hertz)
						&& (decimal)hertz >= this.Minimum
						&& (decimal)hertz <= this.Maximum)
					{
						this.Value = hertz;
					}
					else
					{
						base.ValidateEditText();
					}
					this.UpdateEditText();
				}
				finally
				{
					this._validating = false;
				}
			}

			protected override AccessibleObject CreateAccessibilityInstance()
			{
				return new MainForm.BandwidthNumericUpDown.BandwidthAccessibleObject(this);
			}

			private sealed class BandwidthAccessibleObject : Control.ControlAccessibleObject
			{
				private readonly MainForm.BandwidthNumericUpDown _owner;

				internal BandwidthAccessibleObject(MainForm.BandwidthNumericUpDown owner)
					: base(owner)
				{
					this._owner = owner;
				}

				public override AccessibleRole Role
				{
					get { return AccessibleRole.SpinButton; }
				}

				public override string Value
				{
					get { return MainForm.FormatBandwidth((int)Math.Round(this._owner.Value)); }
					set
					{
						// 读屏回写格式化文本时不做隐式转换；修改统一走键盘和编辑框校验。
					}
				}
			}
		}
	}
}
