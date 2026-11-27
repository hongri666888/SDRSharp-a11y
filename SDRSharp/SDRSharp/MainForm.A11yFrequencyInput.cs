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
			using (FrequencyInputDialog dialog = new FrequencyInputDialog(before, minimum, maximum))
			{
				if (dialog.ShowDialog(this) != DialogResult.OK)
				{
					// 取消也要出声：盲人按 Esc 后若彻底安静，只会以为按键没生效。
					this._accessibilityAnnouncer.Announce("已取消，频率未改变", false);
					return;
				}
				target = dialog.TargetFrequency;
			}
			this.ApplyFrequencyInput(target, before, minimum, maximum);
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
		/// 把目标频率落到 VFO 上。两道关：
		/// 一是先按设备范围预检，超范围直接拒绝并念出上下限；
		/// 二是写完之后回读比对，后端若仍夹了一下就整体回滚，绝不留半截状态。
		/// </summary>
		private void ApplyFrequencyInput(long target, long before, long minimum, long maximum)
		{
			if (maximum > 0L && (target < minimum || target > maximum))
			{
				// 不做静默钳制：夹到边界上，听感就是“按了没反应”，而盲人无处得知是被夹住了。
				this._accessibilityAnnouncer.Announce("频率超出设备范围，" + this.DescribeTunableRange(minimum, maximum) + "，当前 " + this._accessibilityAnnouncer.FormatFrequency(before), false);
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
				this._accessibilityAnnouncer.Diag("FREQ INPUT before=" + before + " target=" + target + " actual=" + actual + " band=" + this._activeBandIndex + " bandChanged=" + (bandChanged ? "1" : "0") + " mode=" + this._vfo.DetectorType.ToString());
			}
			if (bandChanged && this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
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
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append("已调到 ").Append(this._accessibilityAnnouncer.FormatFrequencyFine(actual));
			if (bandChanged && this._activeBandIndex >= 0 && this._activeBandIndex < MainForm._bandPresets.Length)
			{
				stringBuilder.Append("，已进入 ").Append(MainForm._bandPresets[this._activeBandIndex].Name);
			}
			stringBuilder.Append("，").Append(this.DescribeDemodulator());
			stringBuilder.Append("，带宽 ").Append(MainForm.FormatBandwidth(this.FilterBandwidth));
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

		public long TargetFrequency
		{
			get
			{
				return this._targetFrequency;
			}
		}

		public FrequencyInputDialog(long currentFrequency, long minimum, long maximum)
		{
			this._targetFrequency = 0L;
			this.Text = "频率直达输入";
			this.FormBorderStyle = FormBorderStyle.FixedDialog;
			this.StartPosition = FormStartPosition.CenterParent;
			this.MaximizeBox = false;
			this.MinimizeBox = false;
			this.ShowInTaskbar = false;
			this.ClientSize = new Size(468, 158);

			string hint = "输入频率，回车确认，Esc 取消。纯数字按赫兹；加 K 按千赫；加 M 按兆赫。";
			if (maximum > 0L)
			{
				hint += "当前设备范围 " + (minimum / 1000L) + " 千赫 到 " + (maximum / 1000L) + " 千赫。";
			}
			this._hintLabel = new Label();
			this._hintLabel.Text = hint;
			this._hintLabel.Location = new Point(14, 12);
			this._hintLabel.Size = new Size(440, 46);
			this._hintLabel.AccessibleName = "输入说明";
			this._hintLabel.TabStop = false;

			this._inputBox = new TextBox();
			this._inputBox.Location = new Point(14, 64);
			this._inputBox.Size = new Size(440, 24);
			this._inputBox.AccessibleName = "频率";
			this._inputBox.AccessibleDescription = "输入数字。纯数字按赫兹，结尾加 K 按千赫，加 M 按兆赫。";
			this._inputBox.Text = currentFrequency.ToString(CultureInfo.InvariantCulture);
			this._inputBox.TabIndex = 0;

			this._okButton = new Button();
			this._okButton.Text = "确定";
			this._okButton.Location = new Point(258, 104);
			this._okButton.Size = new Size(92, 30);
			this._okButton.AccessibleName = "确定";
			this._okButton.TabIndex = 1;
			this._okButton.Click += new EventHandler(this.HandleOkClick);

			this._cancelButton = new Button();
			this._cancelButton.Text = "取消";
			this._cancelButton.Location = new Point(362, 104);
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
			string error;
			if (!FrequencyInputParser.TryParse(this._inputBox.Text, out hertz, out error))
			{
				// 不关闭对话框：错误用系统消息框说，读屏对它的支持最确定。
				MessageBox.Show(this, error, "频率输入有误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
				this._inputBox.Focus();
				this._inputBox.SelectAll();
				return;
			}
			this._targetFrequency = hertz;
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
		///   带小数点但没单位       -> 拒绝，要求补单位
		/// 全角数字、全角小数点、空格、逗号、下划线会被规整掉。
		/// </summary>
		public static bool TryParse(string raw, out long hertz, out string error)
		{
			hertz = 0L;
			error = null;
			string text = FrequencyInputParser.Normalize(raw);
			if (text.Length == 0)
			{
				error = "请输入频率，例如 118000000、118000K 或 118M";
				return false;
			}
			string lower = text.ToLowerInvariant();
			string numberPart = text;
			double multiplier = 1.0;
			bool unitGiven = false;
			string[] suffixes = new string[] { "khz", "mhz", "\u5343\u8d6b", "\u5146\u8d6b", "hz", "\u5343", "\u5146", "\u8d6b", "k", "m" };
			double[] scales = new double[] { 1000.0, 1000000.0, 1000.0, 1000000.0, 1.0, 1000.0, 1000000.0, 1.0, 1000.0, 1000000.0 };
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
				// 145.5 究竟是 145.5 赫兹还是兆赫？猜错一个量级就完全收不到台，
				// 与其替他猜，不如让他把单位写出来。
				error = "带小数的频率请写清单位，例如 145.5M 表示 145.5 兆赫";
				return false;
			}
			decimal value;
			if (!decimal.TryParse(numberPart, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value))
			{
				error = "无法识别这个频率，请只输入数字，可加 K 或 M";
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
