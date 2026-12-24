using System;
using System.Windows.Forms;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// 解调细节的几个开关，原本只能 Tab 到复选框再用空格切换。
		/// 盲人用户靠 Tab 数位置找这些控件，成功率极低，实际上等于按不到。
		/// 这里把它们搬到 Ctrl+Shift 组里，逐项播报状态。
		///
		/// 全部只写 VFO 上的布尔属性，不碰 DSP、不碰驱动、不碰采样率，
		/// 所以每一项都能独立开关，出问题也只是这一项不生效。
		/// </summary>
		private void ToggleFmStereoForKeyboard()
		{
			if (this.fmStereoCheckBox == null || this._vfo == null)
			{
				this._accessibilityAnnouncer.Announce("FM 立体声不可用", false);
				return;
			}
			// 复选框本身只在 WFM 下启用；这里同步拦一道，免得在 AM 里按下去
			// 改了一个看不见也用不上的状态。
			if (this._vfo.DetectorType != SDRSharp.Radio.DetectorType.WFM)
			{
				this._accessibilityAnnouncer.Announce("FM 立体声只在 WFM 宽带调频下可开关，当前不是 WFM", false);
				return;
			}
			bool next = !this.fmStereoCheckBox.Checked;
			// 走控件赋值：CheckedChanged 里还有 _vfo.FmStereo 与通知链，绕过只改半边。
			this.fmStereoCheckBox.Checked = next;
			string text = next ? "FM 立体声已开启" : "FM 立体声已关闭，改为单声道";
			if (next)
			{
				string hint = this.OnceHint("fm-stereo", "。信号弱的时候关掉立体声，嘶声会小很多");
				if (hint != null)
				{
					text += hint;
				}
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT STEREO on=" + (next ? "1" : "0") + " mode=" + this._vfo.DetectorType);
			}
			this._accessibilityAnnouncer.Announce(text, false);
		}

		/// <summary>
		/// 滤波器窗类型循环。六种窗对旁瓣和音染的影响不同，弱信号下换一种
		/// 可能刚好把邻频压下去，所以做成"按一下换一种、念出名字"，
		/// 不用记当前是第几个。方向固定向前循环，六种一轮很快。
		/// </summary>
		private void CycleFilterTypeForKeyboard()
		{
			if (this.filterTypeComboBox == null)
			{
				this._accessibilityAnnouncer.Announce("滤波器类型不可用", false);
				return;
			}
			int count = this.filterTypeComboBox.Items.Count;
			if (count <= 0)
			{
				this._accessibilityAnnouncer.Announce("滤波器类型不可用", false);
				return;
			}
			int current = this.filterTypeComboBox.SelectedIndex;
			int next = (current < 0) ? 0 : ((current + 1) % count);
			// 走控件赋值，SelectedIndexChanged 里负责写 _vfo.WindowType。
			this.filterTypeComboBox.SelectedIndex = next;
			// 复用既有的 DescribeFilterTypeName，越界时它自己有兜底文案。
			string name = this.DescribeFilterTypeName(next);
			string text = "滤波器类型 " + name + "，第 " + (next + 1) + " 个，共 " + count + " 个";
			string hint = this.OnceHint("filter-type", "。阶数管陡不陡，类型管旁瓣和音染，拿不准就用汉明窗");
			if (hint != null)
			{
				text += hint;
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT FILTERTYPE index=" + next + " name=" + name + " count=" + count);
			}
			this._accessibilityAnnouncer.Announce(text, false);
		}

		/// <summary>
		/// 同步检波（锁定载波）。AM 短波里衰落严重时，包络检波会一阵响一阵轻，
		/// 锁住载波之后声音稳得多，代价是对频率偏差更敏感。
		/// </summary>
		private void ToggleLockCarrierForKeyboard()
		{
			if (this.lockCarrierCheckBox == null || this._vfo == null)
			{
				this._accessibilityAnnouncer.Announce("同步检波不可用", false);
				return;
			}
			SDRSharp.Radio.DetectorType detector = this._vfo.DetectorType;
			bool supported = detector == SDRSharp.Radio.DetectorType.AM || detector == SDRSharp.Radio.DetectorType.DSB
				|| detector == SDRSharp.Radio.DetectorType.USB || detector == SDRSharp.Radio.DetectorType.LSB;
			if (!supported)
			{
				this._accessibilityAnnouncer.Announce("同步检波只在 AM、DSB、USB、LSB 模式下可开关", false);
				return;
			}
			bool next = !this.lockCarrierCheckBox.Checked;
			this.lockCarrierCheckBox.Checked = next;
			string text = next
				? "同步检波已开启，载波被锁住，衰落时会稳一些"
				: "同步检波已关闭，回到包络检波";
			if (next)
			{
				string hint = this.OnceHint("lock-carrier", "。锁住载波之后，频率偏一点就会失真，可以配合微调频率");
				if (hint != null)
				{
					text += hint;
				}
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT SYNCDET on=" + (next ? "1" : "0") + " mode=" + detector);
			}
			this._accessibilityAnnouncer.Announce(text, false);
		}

		/// <summary>
		/// 抗衰落。只有开了同步检波、并且模式是 AM 或 DSB 时才有效，
		/// 所以这里先检查前置条件，而不是让用户按了没反应。
		/// </summary>
		private void ToggleAntiFadingForKeyboard()
		{
			if (this.useAntiFadingCheckBox == null || this.lockCarrierCheckBox == null || this._vfo == null)
			{
				this._accessibilityAnnouncer.Announce("抗衰落不可用", false);
				return;
			}
			if (!this.lockCarrierCheckBox.Checked)
			{
				this._accessibilityAnnouncer.Announce("抗衰落要先开启同步检波", false);
				return;
			}
			SDRSharp.Radio.DetectorType detector = this._vfo.DetectorType;
			if (detector != SDRSharp.Radio.DetectorType.AM && detector != SDRSharp.Radio.DetectorType.DSB)
			{
				this._accessibilityAnnouncer.Announce("抗衰落只在 AM 或 DSB 模式下有效", false);
				return;
			}
			bool next = !this.useAntiFadingCheckBox.Checked;
			this.useAntiFadingCheckBox.Checked = next;
			string text = next ? "抗衰落已开启" : "抗衰落已关闭";
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT ANTIFADING on=" + (next ? "1" : "0"));
			}
			this._accessibilityAnnouncer.Announce(text, false);
		}

		/// <summary>
		/// 静音开关。直接复用静音按钮的点击逻辑（内含"静音且音量为零时恢复音量"
		/// 那条分支），不另写一套，避免两处状态判断走偏。
		/// </summary>
		private void ToggleMuteForKeyboard()
		{
			if (this.muteButton == null || this._vfo == null)
			{
				this._accessibilityAnnouncer.Announce("静音不可用", false);
				return;
			}
			this.muteButton.PerformClick();
			bool muted = this._vfo.Muted;
			string text = muted
				? "已静音"
				: ("已取消静音，音量 " + this.audioGainTrackBar.Value);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT MUTE on=" + (muted ? "1" : "0") + " volume=" + this.audioGainTrackBar.Value);
			}
			this._accessibilityAnnouncer.Announce(text, false);
			this.NoteMuteShortcutAnnounced(muted);
		}
	}
}
