using System;
using System.Windows.Forms;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// 自动增益三参数（阈值、衰减、斜率）的键盘调节。
		/// 之前只有 Ctrl+Shift+F5 一个开关，参数只能靠 Tab 摸到 NumericUpDown 才能改，
		/// 对读屏用户等于不可达。三个参数决定弱信号能否听清、强信号会不会炸，
		/// 短波衰落时衰减时间尤其影响听感。
		/// 步进：粗调（Ctrl+Shift）阈值 5 分贝、衰减 50 毫秒、斜率 1；
		/// 精调（Shift）阈值 1 分贝、衰减 10 毫秒、斜率仍是 1（本来就没有更细的台阶）。
		/// 粗调负责快速跨越量程，精调负责临门一脚，两套步进共用同一条写入通路。
		/// 自动增益关闭时也允许改：这些是预设值，先调好再开是正常用法，
		/// 首次调的时候补一句提示，免得以为没生效。
		/// </summary>
		private const int AgcThresholdStepDb = 5;
		private const int AgcDecayStepMs = 50;
		private const int AgcSlopeStep = 1;
		/// <summary>
		/// 精调步进。阈值 1 分贝是 AGC 能表现出的最小差别量级；
		/// 衰减 10 毫秒在短波衰落时能听出快慢区别，再小就淹没在抖动里了。
		/// </summary>
		private const int AgcThresholdFineStepDb = 1;
		private const int AgcDecayFineStepMs = 10;
		/// <summary>
		/// 阈值刻度到分贝满刻度的固定偏移。判定式是 log10(|采样| × 1000) 大于阈值除以 20，
		/// 换算回来就是「分贝满刻度 大于 阈值 减 60」，与压缩区增益公式无关——
		/// 所以界面上从负 80 调到负 40，听感几乎不动。这里只把真实门限念出来，刻度一格不改。
		/// 量程下限收到负 80 是为读屏用户砍掉空转：更低的刻度对应膝点低于负 140 分贝满刻度，
		/// 比 24 位噪声底还低，调下去和负 80 输出完全一样，等于一段按不出变化的路。
		/// </summary>
		private const int AgcThresholdOffsetDb = -60;

		/// <summary>
		/// 撞墙播报的最小间隔。按住键时 Windows 以 30 毫秒一次重复触发，
		/// 防抖窗口（默认 250 毫秒）只能把它压到每秒 4 条「已达最大」，
		/// 对这个场景仍然吵。同参数同方向 800 毫秒内重复撞墙直接静默，
		/// 松手后再按（间隔通常超过 800 毫秒）照样出声。
		/// </summary>
		private const int AgcWallRepeatMs = 800;
		private string _agcWallKey;
		private DateTime _agcWallAt;

		private void AdjustAgcThresholdForKeyboard(int direction, bool fine)
		{
			this.AdjustAgcParameterForKeyboard(this.agcThresholdNumericUpDown, direction,
				fine ? MainForm.AgcThresholdFineStepDb : MainForm.AgcThresholdStepDb,
				"自动增益阈值", "threshold", string.Empty, true, MainForm.AgcThresholdOffsetDb);
		}

		private void AdjustAgcDecayForKeyboard(int direction, bool fine)
		{
			this.AdjustAgcParameterForKeyboard(this.agcDecayNumericUpDown, direction,
				fine ? MainForm.AgcDecayFineStepMs : MainForm.AgcDecayStepMs,
				"自动增益衰减", "decay", " 毫秒", false, 0);
		}

		private void AdjustAgcSlopeForKeyboard(int direction, bool fine)
		{
			this.AdjustAgcParameterForKeyboard(this.agcSlopeNumericUpDown, direction,
				MainForm.AgcSlopeStep, "自动增益斜率", "slope", string.Empty, false, 0);
		}

		/// <summary>
		/// 三个参数共用一条通路：取控件当前值、按步进加减、贴边、写回控件（再由 ValueChanged 落到 VFO）、播报。
		/// 走控件而不是直接写 _vfo：ValueChanged 里还有 NotifyPropertyChanged 那条链，绕过去只改了半边。
		/// </summary>
		private void AdjustAgcParameterForKeyboard(NumericUpDown control, int direction, int step,
			string label, string diagKey, string unit, bool decibels, int decibelOffset)
		{
			if (control == null || this._vfo == null)
			{
				this._accessibilityAnnouncer.Announce("自动增益参数不可用", false);
				return;
			}
			if (this.agcCheckBox != null && !this.agcCheckBox.Enabled)
			{
				this._accessibilityAnnouncer.Announce("当前模式不支持自动增益", false);
				return;
			}
			int minimum = Decimal.ToInt32(control.Minimum);
			int maximum = Decimal.ToInt32(control.Maximum);
			int current = Decimal.ToInt32(control.Value);
			int next = current + direction * step;
			if (next > maximum)
			{
				next = maximum;
			}
			if (next < minimum)
			{
				next = minimum;
			}
			if (next != current)
			{
				control.Value = next;
			}
			string text = decibels
				? (label + " " + MainForm.FormatDecibels(next))
				: (label + " " + next.ToString() + unit);
			bool atWall = (next == current);
			if (atWall)
			{
				if (next >= maximum)
				{
					text += "，已达最大";
				}
				else if (next <= minimum)
				{
					text += "，已达最小";
				}
			}
			// 只在数值真的变了的时候补门限：撞墙那句已经够长，再拖半句就听不清重点。
			if (decibels && decibelOffset != 0 && !atWall)
			{
				text += "，门限" + MainForm.FormatDecibels(next + decibelOffset) + "满刻度";
			}
			bool agcOn = this.agcCheckBox != null && this.agcCheckBox.Checked;
			if (!agcOn)
			{
				string hint = this.OnceHint("agc-parameter-when-off", "。自动增益已关闭，改好的参数开启后生效");
				if (hint != null)
				{
					text += hint;
				}
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT AGC param=" + diagKey + " value=" + next
					+ " dir=" + direction + " on=" + (agcOn ? "1" : "0"));
			}
			if (atWall)
			{
				string wallKey = diagKey + ":" + direction;
				bool repeated = (this._agcWallKey == wallKey)
					&& ((DateTime.Now - this._agcWallAt).TotalMilliseconds < (double)MainForm.AgcWallRepeatMs);
				this._agcWallKey = wallKey;
				this._agcWallAt = DateTime.Now;
				if (repeated)
				{
					return;
				}
			}
			else
			{
				this._agcWallKey = null;
			}
			this._accessibilityAnnouncer.Announce(text, true);
		}
	}
}
