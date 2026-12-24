using SDRSharp.Radio;
using System;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// 频率直达输入的应用级下限。RTL 前端把 MinimumTunableFrequency 报成 0（短波直接采样
		/// 确实从 0 起），设备范围预检因此在 RTL 上形同虚设：只输 118 这种纯整数会被当成
		/// 118 赫兹，一路调到硬件上还念「已调到」。取 100 千赫——比它更低的台这套设备也收
		/// 不到，留一档余量又不至于拦掉长波。
		/// </summary>
		internal const long MinimumInputFrequencyHz = 100000L;

		/// <summary>
		/// 频率不在任何预置波段里时的统一措辞。活动波段是「上次进入的那个」，频率调到所有
		/// 波段之外时它不会跟着变；播报若照读它的名字，就会把 6.9 兆赫说成「调频广播」。
		/// </summary>
		internal const string OutsideAnyBandText = "不属于任何波段";

		/// <summary>
		/// 波段名匹配用的规整：去空白、全角数字与括号转半角、字母转小写。
		/// 只做字符串归一，不做任何频率换算。
		/// </summary>
		private static string NormalizeBandQuery(string raw)
		{
			if (string.IsNullOrEmpty(raw))
			{
				return string.Empty;
			}
			StringBuilder builder = new StringBuilder(raw.Length);
			for (int i = 0; i < raw.Length; i++)
			{
				char c = raw[i];
				if (char.IsWhiteSpace(c))
				{
					continue;
				}
				if (c == '（')
				{
					c = '(';
				}
				else if (c == '）')
				{
					c = ')';
				}
				else if (c >= '０' && c <= '９')
				{
					c = (char)('0' + (c - '０'));
				}
				else if (c >= 'Ａ' && c <= 'Ｚ')
				{
					c = (char)('a' + (c - 'Ａ'));
				}
				else if (c >= 'A' && c <= 'Z')
				{
					c = (char)(c + 32);
				}
				builder.Append(c);
			}
			return builder.ToString();
		}

		/// <summary>
		/// 把「49米」「业余40米」「航空」这类波段名解析成预置波段的序号。
		/// 纯数字不当波段名——那是在说频率，交给数字解析。
		/// 命中多个时优先「名字完全相等」，其次「名字以输入结尾」（49米 → 短波49米）；
		/// 仍不唯一就报错让用户写全，不替人挑一个：挑错就是把频率搬到另一个波段，盲人察觉不到。
		/// 返回 false 且 error 为 null，表示这条输入压根不像波段名（例如 118.1 忘了写单位），
		/// 调用方应当回到数字解析的错误提示。
		/// </summary>
		internal static bool TryResolveBandName(string raw, out int index, out string error)
		{
			index = -1;
			error = null;
			string query = MainForm.NormalizeBandQuery(raw);
			if (query.Length == 0)
			{
				return false;
			}
			bool hasWord = false;
			for (int i = 0; i < query.Length; i++)
			{
				if (!char.IsDigit(query[i]) && query[i] != '.')
				{
					hasWord = true;
					break;
				}
			}
			if (!hasWord)
			{
				return false;
			}
			int exact = -1;
			int strongSuffix = -1;
			int strongCount = 0;
			int weakSuffix = -1;
			int weakCount = 0;
			int looseIndex = -1;
			int looseCount = 0;
			for (int i = 0; i < MainForm._bandPresets.Length; i++)
			{
				string name = MainForm.NormalizeBandQuery(MainForm._bandPresets[i].Name);
				if (name == query)
				{
					exact = i;
					break;
				}
				if (name.EndsWith(query, StringComparison.Ordinal))
				{
					// 「2米」既是业余2米，也挂在业余12米的尾巴上。
					// 结尾前面紧挨着数字的算弱匹配，只有在没有强匹配时才用。
					int at = name.Length - query.Length;
					if (at > 0 && char.IsDigit(name[at - 1]))
					{
						weakCount++;
						if (weakSuffix < 0)
						{
							weakSuffix = i;
						}
					}
					else
					{
						strongCount++;
						if (strongSuffix < 0)
						{
							strongSuffix = i;
						}
					}
					continue;
				}
				if (name.IndexOf(query, StringComparison.Ordinal) >= 0)
				{
					looseCount++;
					if (looseIndex < 0)
					{
						looseIndex = i;
					}
				}
			}
			if (exact >= 0)
			{
				index = exact;
				return true;
			}
			if (strongCount == 1)
			{
				index = strongSuffix;
				return true;
			}
			if (strongCount == 0 && looseCount == 1)
			{
				index = looseIndex;
				return true;
			}
			if (strongCount == 0 && looseCount == 0 && weakCount == 1)
			{
				index = weakSuffix;
				return true;
			}
			int matchCount = (strongCount > 0) ? strongCount : ((looseCount > 0) ? looseCount : weakCount);
			if (matchCount == 0)
			{
				error = "没有叫这个名字的波段。可以写 短波49米、业余40米、航空通信、中波广播、调频广播，也可以直接输入频率。";
				return false;
			}
			StringBuilder list = new StringBuilder();
			list.Append("匹配到 ").Append(matchCount).Append(" 个波段：");
			int shown = 0;
			for (int i = 0; i < MainForm._bandPresets.Length && shown < 5; i++)
			{
				string name = MainForm.NormalizeBandQuery(MainForm._bandPresets[i].Name);
				bool hit;
				if (strongCount > 0)
				{
					if (!name.EndsWith(query, StringComparison.Ordinal))
					{
						continue;
					}
					int at = name.Length - query.Length;
					hit = !(at > 0 && char.IsDigit(name[at - 1]));
				}
				else if (looseCount > 0)
				{
					hit = name.IndexOf(query, StringComparison.Ordinal) >= 0
						&& !name.EndsWith(query, StringComparison.Ordinal);
				}
				else
				{
					hit = name.EndsWith(query, StringComparison.Ordinal);
				}
				if (!hit)
				{
					continue;
				}
				if (shown > 0)
				{
					list.Append("、");
				}
				list.Append(MainForm._bandPresets[i].Name);
				shown++;
			}
			list.Append("。请把名字写完整一点，例如带上短波或业余");
			error = list.ToString();
			return false;
		}

		/// <summary>
		/// 按波段序号跳进去：取该波段频率区间的中点，并显式指定该波段的原生模式。
		/// 复用 ApplyFrequencyInput 的同一条通路（设备范围预检、写入后回读比对、跨波段换模式），
		/// 不另起一套下发逻辑；模式显式给出，就不走「按模式搬频率」那条分支。
		/// </summary>
		private void ApplyBandJump(int bandIndex)
		{
			if (bandIndex < 0 || bandIndex >= MainForm._bandPresets.Length)
			{
				return;
			}
			MainForm.BandPreset preset = MainForm._bandPresets[bandIndex];
			long center = preset.MinimumFrequency + (preset.MaximumFrequency - preset.MinimumFrequency) / 2L;
			long before = this.Frequency;
			long minimum = 0L;
			long maximum = 0L;
			this.GetTunableFrequencyRange(out minimum, out maximum);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("BAND JUMP index=" + bandIndex + " name=" + preset.Name + " center=" + center + " from=" + before + " mode=" + preset.Mode.ToString());
			}
			this.ApplyFrequencyInput(center, before, minimum, maximum, preset.Mode);
		}

		/// <summary>
		/// Ctrl+Shift+G：频率直达输入。
		/// 只把用户给的数字和单位换算成赫兹，之后完全交给既有的 SetFrequency 通路，
		/// 所以改频后的副作用（中心频率、VFO、波段归属）与手调一模一样，不另起一套。
		/// </summary>
		private void ShowFrequencyInputDialog()
		{
			if (this._vfo == null || this._frontendController == null)
			{
				this._accessibilityAnnouncer.Announce("尚未连接设备，无法输入频率", false);
				return;
			}
			long before = this.Frequency;
			long minimum = 0L;
			long maximum = 0L;
			this.GetTunableFrequencyRange(out minimum, out maximum);
			long target;
			SDRSharp.Radio.DetectorType? targetMode;
			int targetBand = -1;
			using (FrequencyInputDialog dialog = new FrequencyInputDialog(before, minimum, maximum))
			{
				if (dialog.ShowDialog(this) != DialogResult.OK)
				{
					// 取消也要出声：盲人按 Esc 后若彻底安静，只会以为按键没生效。
					this._accessibilityAnnouncer.Announce("已取消，频率未改变", false);
					return;
				}
				target = dialog.TargetFrequency;
				targetMode = dialog.TargetMode;
				targetBand = dialog.TargetBandIndex;
			}
			if (targetBand >= 0)
			{
				this.ApplyBandJump(targetBand);
				return;
			}
			this.ApplyFrequencyInput(target, before, minimum, maximum, targetMode);
		}

		/// <summary>
		/// 取当前后端的可调频率范围（含频率偏移），与 ApplyFrequencyBoundaries 用同一套边界。
		/// 不可调谐的后端（例如文件回放）返回 0/0，表示不做范围预检。
		/// </summary>
		private void GetTunableFrequencyRange(out long minimum, out long maximum)
		{
			minimum = 0L;
			maximum = 0L;
			if (!this.SourceIsTunable)
			{
				return;
			}
			ITunableSource tunableSource = this._frontendController as ITunableSource;
			if (tunableSource == null)
			{
				return;
			}
			minimum = tunableSource.MinimumTunableFrequency + this._frequencyShift;
			maximum = tunableSource.MaximumTunableFrequency + this._frequencyShift;
			if (minimum < 0L)
			{
				minimum = 0L;
			}
			if (maximum < 0L)
			{
				maximum = 0L;
			}
		}

		private string DescribeTunableRange(long minimum, long maximum)
		{
			if (maximum <= 0L)
			{
				return "无法确定设备范围";
			}
			return "可用 " + this._accessibilityAnnouncer.FormatFrequency(minimum) + " 到 " + this._accessibilityAnnouncer.FormatFrequency(maximum);
		}

		/// <summary>
		/// 当前频率是否真的落在活动波段范围内。只回答事实，不改归属——改归属会让后面的
		/// 模式键把参数写进另一个格子，那是另一件事。
		/// </summary>
		private bool FrequencyBelongsToActiveBand()
		{
			return this.FrequencyBelongsToActiveBand(this.Frequency);
		}

		private bool FrequencyBelongsToActiveBand(long frequency)
		{
			if (this._vfo == null)
			{
				return false;
			}
			if (this._activeBandIndex < 0 || this._activeBandIndex >= MainForm._bandPresets.Length)
			{
				return false;
			}
			MainForm.BandPreset active = MainForm._bandPresets[this._activeBandIndex];
			return (frequency >= active.MinimumFrequency && frequency <= active.MaximumFrequency);
		}

		/// <summary>
		/// 频率是否落在所有预置波段之外。与「不属于活动波段」不是一回事：活动波段为 -1
		/// 时后者也会成立，而 145.5 兆赫其实在业余2米里，那样念就是假话。
		/// </summary>
		private bool FrequencyOutsideAllBands(long frequency)
		{
			return (this.FindBandIndexForFrequency(frequency) < 0);
		}

		/// <summary>
		/// 把目标频率落到 VFO 上。两道关：
		/// 一是先按设备范围预检，超范围直接拒绝并念出上下限；
		/// 二是写完之后回读比对，后端若仍夹了一下就整体回滚，绝不留半截状态。
		/// </summary>
		private void ApplyFrequencyInput(long target, long before, long minimum, long maximum, SDRSharp.Radio.DetectorType? mode)
		{
			if (target < MainForm.MinimumInputFrequencyHz)
			{
				// 不替用户猜量级：118 既可能是 118 赫兹也可能是 118 兆赫，猜错一个量级就
				// 完全收不到台，所以只把两种能用的写法说出来。
				string tooLow = "频率太低，" + this._accessibilityAnnouncer.FormatFrequencyAt(target, 1L)
					+ " 低于最低可用频率 " + this._accessibilityAnnouncer.FormatFrequency(MainForm.MinimumInputFrequencyHz)
					+ "，当前 " + this._accessibilityAnnouncer.FormatFrequency(before);
				if (mode.HasValue)
				{
					tooLow += "。没写单位时纯整数按赫兹算，要兆赫请加 M，或者写成带小数的，例如 118.1";
				}
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("FREQ REJECT tooLow target=" + target + " floor=" + MainForm.MinimumInputFrequencyHz + " before=" + before + " want=" + (mode.HasValue ? mode.Value.ToString() : "-"));
				}
				this._accessibilityAnnouncer.Announce(tooLow, false);
				return;
			}
			if (maximum > 0L && (target < minimum || target > maximum))
			{
				// 不做静默钳制：夹到边界上，听感就是“按了没反应”，而盲人无处得知是被夹住了。
				string outOfRange = "频率超出设备范围，" + this.DescribeTunableRange(minimum, maximum) + "，当前 " + this._accessibilityAnnouncer.FormatFrequency(before);
				if (mode.HasValue)
				{
					// 写了模式却没写单位：纯整数按赫兹算，多半就是这个原因才落到范围外。
					// 不替他改量级（改错一个量级完全收不到台），但把两种能用的写法直接说出来，
					// 省得他在“超范围”这句话上来回试。
					outOfRange += "。没写单位时纯整数按赫兹算，要兆赫请加 M，或者写成带小数的，例如 118.1";
				}
				this._accessibilityAnnouncer.Announce(outOfRange, false);
				return;
			}
			bool suppressBandConstraint = this._suppressBandConstraint;
			// 频率直达的前提是“说哪到哪”。不抑制波段约束时，ConstrainFrequencyForActiveBand
			// 会把跨波段的输入直接改写成当前波段下限 —— 输入 118 兆却落到 87 兆，就是这个原因。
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
			if (actual != target)
			{
				this.SetFrequency(before, false);
				this._accessibilityAnnouncer.Announce("无法调到 " + this._accessibilityAnnouncer.FormatFrequency(target) + "，设备允许 " + this.DescribeTunableRange(minimum, maximum) + "，已保持原频率", false);
				return;
			}
			// 频率已经跨过波段边界：让波段归属跟上，否则后面按模式键会把参数写进上一个波段的格子。
			bool bandChanged = this.ActivateBandForCurrentFrequency();
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				// 埋点要放在分支之前：跨波段那条路下面会提前 return，
				// 写在后面就永远记不到日志。
				this._accessibilityAnnouncer.Diag("FREQ INPUT before=" + before + " target=" + target + " actual=" + actual + " band=" + this._activeBandIndex + " bandChanged=" + (bandChanged ? "1" : "0") + " mode=" + this._vfo.DetectorType.ToString() + " want=" + (mode.HasValue ? mode.Value.ToString() : "-"));
			}
			if (this._accessibilityAnnouncer.DiagEnabled && !bandChanged && !this.FrequencyBelongsToActiveBand())
			{
				this._accessibilityAnnouncer.Diag("FREQ INPUT outsideBand freq=" + actual + " band=" + this._activeBandIndex);
			}
			// 用户写了模式就按他说的来，不再套「波段原生模式」那条兜底。
			// 两条互斥：说了 118.1AM 就是 118.1 兆赫调幅，不能因为航空波段的原生模式
			// 恰好是 AM 就跳过、也不能反过来把它改成别的。
			bool modeFailed = false;
			if (mode.HasValue)
			{
				SDRSharp.Radio.DetectorType wantedMode = mode.Value;
				RadioButton wantedButton = this.FindModeRadioButton(wantedMode);
				if (wantedButton == null)
				{
					modeFailed = true;
				}
				else if (this._vfo.DetectorType != wantedMode)
				{
					// 只走单选按钮这条通路：它换解调器，并按这个波段这个模式的格子装参数，
					// 但不做 SwitchDemodulatorByKeyboard 那套「搬去这个模式的归属波段」。
					// 用户已经把频率说清了，再搬一次就是把 118.1 拖到中波去。
					this.SelectModeRadioButton(wantedButton);
					modeFailed = this._vfo.DetectorType != wantedMode;
				}
			}
			else if (bandChanged && this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				// 只改频率不改模式，会留下「航空通信 + WFM 200 千赫」
				// 这种什么也收不到的组合。跨进新波段时
				// 一律用该波段的原生模式，与 Ctrl+Shift+J/K 进波段的语义一致；
				// 同一波段内微调频率则完全不动模式。
				// 完整限定名，理由同其他 A11y 分文件：不与同名属性混淆。
				SDRSharp.Radio.DetectorType nativeMode = MainForm._bandPresets[this._activeBandIndex].Mode;
				if (this._vfo.DetectorType != nativeMode)
				{
					RadioButton nativeButton = this.FindModeRadioButton(nativeMode);
					if (nativeButton != null)
					{
						// 交给既有的模式切换通路：参数、带宽、播报全由它负责，
						// 这里不再重复播一遍，否则会打断前一条语音。
						this.SwitchDemodulatorByKeyboard(nativeButton);
						return;
					}
				}
			}
			// 跨进新波段、而当前模式又正好是该波段的原生模式时，上面两条分支都不触发：
			// 模式没变，SwitchDemodulatorByKeyboard 也不走，于是这个波段自己那一格
			// （静噪、带宽、步进、滤波类型…）就没人装。补一次，语义与进波段一致。
			if (bandChanged && !modeFailed)
			{
				this.ApplyActiveBandStateForNativeMode();
			}
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("已调到 ").Append(this._accessibilityAnnouncer.FormatFrequencyFine(actual));
			if (bandChanged && this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				stringBuilder.Append("，已进入 ").Append(MainForm._bandPresets[this._activeBandIndex].Name);
			}
			else if (this.FrequencyOutsideAllBands(actual))
			{
				// 不属于任何预置波段就直说，不能让人以为还在上一个波段里。
				stringBuilder.Append("，").Append(MainForm.OutsideAnyBandText);
			}
			stringBuilder.Append("，").Append(this.DescribeDemodulator());
			stringBuilder.Append("，带宽 ").Append(MainForm.FormatBandwidth(this.FilterBandwidth));
			if (modeFailed)
			{
				stringBuilder.Append("，但这个模式没能生效");
			}
			stringBuilder.Append(this.DescribeSamplingSwitchHint());
			this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
		}
	}

	/// <summary>
	/// 频率直达输入的模态对话框。
	/// 之所以要单开窗而不嵌在主窗体里：主窗体挂着全局键盘过滤器 SpectrumKeyFilter，
	/// 它只在主窗体自己持焦时才接管（见 PreFilterMessage 里对 ActiveForm 的判断），
	/// 对话框一弹出过滤器就自动放行，数字键不会被当成快捷键吃掉。
	/// </summary>
	internal sealed class FrequencyInputDialog : Form
	{
		private readonly Label _hintLabel;
		private readonly TextBox _inputBox;
		private readonly Button _okButton;
		private readonly Button _cancelButton;
		private long _targetFrequency;
		private SDRSharp.Radio.DetectorType? _targetMode;
		private int _targetBandIndex;

		public long TargetFrequency
		{
			get
			{
				return this._targetFrequency;
			}
		}

		public SDRSharp.Radio.DetectorType? TargetMode
		{
			get
			{
				return this._targetMode;
			}
		}

		/// <summary>跳进某个预置波段的请求；-1 表示这次输入的是频率。</summary>
		public int TargetBandIndex
		{
			get
			{
				return this._targetBandIndex;
			}
		}

		public FrequencyInputDialog(long currentFrequency, long minimum, long maximum)
		{
			this._targetFrequency = 0L;
			this._targetMode = null;
			this._targetBandIndex = -1;
			this.Text = "频率直达输入";
			this.FormBorderStyle = FormBorderStyle.FixedDialog;
			this.StartPosition = FormStartPosition.CenterParent;
			this.MaximizeBox = false;
			this.MinimizeBox = false;
			this.ShowInTaskbar = false;
			this.ClientSize = new Size(468, 178);

			string hint = "输入频率，回车确认，Esc 取消。纯数字按赫兹；加 K 按千赫；加 M 按兆赫。结尾可加模式，例如 118.1AM。也能直接写波段名，例如 49米、业余40米、航空通信，会跳到该波段中间。";
			long usableMinimum = (minimum > 0L) ? minimum : MainForm.MinimumInputFrequencyHz;
			if (maximum > 0L)
			{
				hint += "当前可用范围 " + (usableMinimum / 1000L) + " 千赫 到 " + (maximum / 1000L) + " 千赫。";
			}
			this._hintLabel = new Label();
			this._hintLabel.Text = hint;
			this._hintLabel.Location = new Point(14, 10);
			this._hintLabel.Size = new Size(440, 64);
			this._hintLabel.AccessibleName = "输入说明";
			this._hintLabel.TabStop = false;

			this._inputBox = new TextBox();
			this._inputBox.Location = new Point(14, 82);
			this._inputBox.Size = new Size(440, 24);
			this._inputBox.AccessibleName = "频率";
			this._inputBox.AccessibleDescription = "输入数字。纯数字按赫兹，结尾加 K 按千赫，加 M 按兆赫。结尾还能加模式：AM、FM、NFM、LSB、USB、CW，例如 118.1AM 表示 118.1 兆赫调幅；带模式又带小数点、没写单位时按兆赫算。也可以直接写波段名，例如 49米、业余40米、航空通信，会跳到这个波段的中间频率。";
			this._inputBox.Text = currentFrequency.ToString(CultureInfo.InvariantCulture);
			this._inputBox.TabIndex = 0;

			this._okButton = new Button();
			this._okButton.Text = "确定";
			this._okButton.Location = new Point(258, 126);
			this._okButton.Size = new Size(92, 30);
			this._okButton.AccessibleName = "确定";
			this._okButton.TabIndex = 1;
			this._okButton.Click += new EventHandler(this.HandleOkClick);

			this._cancelButton = new Button();
			this._cancelButton.Text = "取消";
			this._cancelButton.Location = new Point(362, 126);
			this._cancelButton.Size = new Size(92, 30);
			this._cancelButton.AccessibleName = "取消";
			this._cancelButton.TabIndex = 2;
			this._cancelButton.DialogResult = DialogResult.Cancel;

			this.AcceptButton = this._okButton;
			this.CancelButton = this._cancelButton;
			this.Controls.Add(this._hintLabel);
			this.Controls.Add(this._inputBox);
			this.Controls.Add(this._okButton);
			this.Controls.Add(this._cancelButton);
			this.Shown += new EventHandler(this.HandleShown);
		}

		private void HandleShown(object sender, EventArgs e)
		{
			// 预填当前频率并全选：读屏会念出基准值，盲人改末几位即可，不必整串重打。
			this._inputBox.Focus();
			this._inputBox.SelectAll();
		}

		private void HandleOkClick(object sender, EventArgs e)
		{
			long hertz;
			SDRSharp.Radio.DetectorType? mode;
			string error;
			if (!FrequencyInputParser.TryParse(this._inputBox.Text, out hertz, out mode, out error))
			{
				// 数字解析失败，再当波段名试一次：「49米」「业余40米」这类输入本来就该按波段理解。
				// 顺序不能反——118.1AM 里也带字母，先认波段会把合法频率判错。
				int bandIndex;
				string bandError;
				if (MainForm.TryResolveBandName(this._inputBox.Text, out bandIndex, out bandError))
				{
					this._targetFrequency = 0L;
					this._targetMode = null;
					this._targetBandIndex = bandIndex;
					this.DialogResult = DialogResult.OK;
					this.Close();
					return;
				}
				// 两边都不认：有波段提示就用波段那条（更具体），否则报数字那条。
				// 不关闭对话框：错误用系统消息框说，读屏对它的支持最确定。
				string message = (bandError != null) ? bandError : error;
				MessageBox.Show(this, message, "输入有误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
				this._inputBox.Focus();
				this._inputBox.SelectAll();
				return;
			}
			this._targetFrequency = hertz;
			this._targetMode = mode;
			this._targetBandIndex = -1;
			this.DialogResult = DialogResult.OK;
			this.Close();
		}
	}

	internal static class FrequencyInputParser
	{
		/// <summary>
		/// 解析用户输入。规则（判据：宁可要求写清单位，也不替用户猜量级）：
		///   纯整数                -> 赫兹
		///   结尾 K / KHZ / 千(赫)  -> 千赫
		///   结尾 M / MHZ / 兆(赫)  -> 兆赫
		///   结尾 HZ / 赫          -> 赫兹
		///   带小数点但没单位       -> 拒绝，要求补单位（结尾带了模式时按兆赫处理）
		///   结尾带模式（AM/FM/NFM/WFM/LSB/USB/DSB/CW/RAW） -> 顺带切到这个模式
		/// 全角数字、全角小数点、空格、逗号、下划线会被规整掉。
		/// </summary>
		public static bool TryParse(string raw, out long hertz, out SDRSharp.Radio.DetectorType? mode, out string error)
		{
			mode = null;
			hertz = 0L;
			error = null;
			string text = FrequencyInputParser.Normalize(raw);
			if (text.Length == 0)
			{
				error = "请输入频率，例如 118000000、118000K、118M 或 118.1AM";
				return false;
			}
			string lower = text.ToLowerInvariant();
			// 先剥模式后缀，再解析单位——顺序不能反："am" 结尾里含单位 "m"，
			// 反过来会把 118.1AM 解析成 "118.1A" 兆赫，直接报无法识别。
			// 长后缀优先（wfm/nfm 在 fm 之前、dsb 在 sb 类之前），否则 145.5WFM 会被切成 "145.5W"。
			string[] modeSuffixes = new string[] { "wfm", "nfm", "lsb", "usb", "dsb", "raw", "cw", "fm", "am" };
			SDRSharp.Radio.DetectorType[] modeValues = new SDRSharp.Radio.DetectorType[]
			{
				SDRSharp.Radio.DetectorType.WFM,
				SDRSharp.Radio.DetectorType.NFM,
				SDRSharp.Radio.DetectorType.LSB,
				SDRSharp.Radio.DetectorType.USB,
				SDRSharp.Radio.DetectorType.DSB,
				SDRSharp.Radio.DetectorType.RAW,
				SDRSharp.Radio.DetectorType.CW,
				SDRSharp.Radio.DetectorType.WFM,
				SDRSharp.Radio.DetectorType.AM
			};
			for (int i = 0; i < modeSuffixes.Length; i++)
			{
				// 必须留至少一个字符：单写 "AM" 不是频率，交给下面的空串判据去报错。
				if (lower.Length > modeSuffixes[i].Length && lower.EndsWith(modeSuffixes[i], StringComparison.Ordinal))
				{
					mode = modeValues[i];
					text = text.Substring(0, text.Length - modeSuffixes[i].Length);
					lower = text.ToLowerInvariant();
					break;
				}
			}
			if (text.Length == 0)
			{
				error = "请输入频率，例如 118000000、118000K、118M 或 118.1AM";
				return false;
			}
			string numberPart = text;
			double multiplier = 1.0;
			bool unitGiven = false;
			// 长后缀必须排在它的短后缀前面（吉赫兹在吉赫之前、千赫兹在千赫与赫兹之前），否则会被切短。
			// 后排这几个是口语全称「赫兹」：用户说 118 兆赫兹 / 500 赫兹 时以前落不到任何后缀，直接报无法识别。
			string[] suffixes = new string[] { "ghz", "khz", "mhz", "\u5343\u8d6b\u5179", "\u5146\u8d6b\u5179", "\u5409\u8d6b\u5179", "\u5343\u8d6b", "\u5146\u8d6b", "\u5409\u8d6b", "\u8d6b\u5179", "hz", "\u5343", "\u5146", "\u5409", "\u8d6b", "k", "m" };
			double[] scales = new double[] { 1000000000.0, 1000.0, 1000000.0, 1000.0, 1000000.0, 1000000000.0, 1000.0, 1000000.0, 1000000000.0, 1.0, 1.0, 1000.0, 1000000.0, 1000000000.0, 1.0, 1000.0, 1000000.0 };
			for (int i = 0; i < suffixes.Length; i++)
			{
				string suffix = suffixes[i];
				if (lower.Length > suffix.Length && lower.EndsWith(suffix, StringComparison.Ordinal))
				{
					numberPart = text.Substring(0, text.Length - suffix.Length);
					multiplier = scales[i];
					unitGiven = true;
					break;
				}
			}
			if (numberPart.IndexOf('.') >= 0 && !unitGiven)
			{
				if (mode.HasValue)
				{
					// 写了模式就等于给了上下文：无线电里带小数的频率一律是兆赫
					// （118.1AM、99.5FM、7.05LSB 都是这个写法）。没有上下文时才拒绝猜量级，
					// 这里既有上下文、播报又会把完整频率念出来，猜错了用户一听就知道。
					multiplier = 1000000.0;
					unitGiven = true;
				}
				else
				{
					// 145.5 究竟是 145.5 赫兹还是兆赫？与其替他猜，不如让他把单位写出来。
					error = "带小数的频率请写清单位，例如 145.5M 表示 145.5 兆赫，也可以写成 145.5USB";
					return false;
				}
			}
			decimal value;
			if (!decimal.TryParse(numberPart, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value))
			{
				error = "无法识别这个频率，请只输入数字，可加 K 或 M 做单位，也可在结尾加模式，例如 118.1AM";
				return false;
			}
			if (value <= 0m)
			{
				error = "频率必须大于零";
				return false;
			}
			decimal scaled = value * (decimal)multiplier;
			if (scaled >= 1000000000000000m)
			{
				error = "数值太大，请检查单位是否写错";
				return false;
			}
			long parsed = (long)decimal.Round(scaled, 0, MidpointRounding.AwayFromZero);
			if (parsed <= 0L)
			{
				error = "频率必须大于零";
				return false;
			}
			hertz = parsed;
			return true;
		}

		private static string Normalize(string raw)
		{
			if (raw == null)
			{
				return string.Empty;
			}
			StringBuilder stringBuilder = new StringBuilder(raw.Length);
			for (int i = 0; i < raw.Length; i++)
			{
				char c = raw[i];
				if (c >= '\uFF10' && c <= '\uFF19')
				{
					// 中文输入法下的全角数字
					stringBuilder.Append((char)('0' + (c - '\uFF10')));
					continue;
				}
				if (c == '\uFF0E')
				{
					stringBuilder.Append('.');
					continue;
				}
				if (char.IsWhiteSpace(c) || c == ',' || c == '_')
				{
					continue;
				}
				stringBuilder.Append(c);
			}
			return stringBuilder.ToString();
		}
	}
}
