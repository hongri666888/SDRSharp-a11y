using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SDRSharp.Radio;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// 按波段记忆音量。音量在 SDR# 里是全局单值（配置键 audioGain，25–60 分贝）：
		/// ApplyAudioGainForCurrentDetector 把界面值原样写进流控，不按模式也不按波段折算。
		/// 同一个分贝数下，WFM 鉴频、AM 包络检波、SSB 乘积检波的响度差得很远，
		/// 换波段就忽大忽小——用户日志里各波段平均音量从 32.6 到 43.8 分贝，跨了 11 分贝。
		/// 这里给每个波段配一份自己的音量：进波段自动恢复，调音量自动回写。
		/// 判据选"波段"而不是"解调模式"：用户按波段听，说出来的也是"这个波段"。
		/// </summary>
		private const string BandVolumeSettingKey = "A11y.BandVolume";

		private readonly Dictionary<int, int> _bandVolumeByIndex = new Dictionary<int, int>();
		private string _bandVolumeSavedText = string.Empty;

		/// <summary>
		/// 配置形如 "0:39;16:44;25:43"，含义是「波段序号:分贝」。
		/// 认不出的项单独跳过，不因为一条坏数据整份放弃。
		/// </summary>
		private void LoadBandVolumes()
		{
			this._bandVolumeByIndex.Clear();
			string text = Utils.GetStringSetting(MainForm.BandVolumeSettingKey, string.Empty);
			this._bandVolumeSavedText = text;
			if (string.IsNullOrEmpty(text))
			{
				return;
			}
			string[] entries = text.Split(';');
			for (int i = 0; i < entries.Length; i++)
			{
				string entry = entries[i].Trim();
				if (entry.Length == 0)
				{
					continue;
				}
				string[] parts = entry.Split(':');
				if (parts.Length != 2)
				{
					continue;
				}
				int bandIndex;
				int volume;
				if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out bandIndex)
					|| !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out volume)
					|| bandIndex < 0
					|| bandIndex >= MainForm._bandPresets.Length)
				{
					continue;
				}
				this._bandVolumeByIndex[bandIndex] = volume;
			}
		}

		/// <summary>
		/// 只在内容真变了才写盘：换波段会调到这里，而配置是整份 XML 重写，
		/// 不做比较就是每次切波段都白写一次盘。
		/// </summary>
		private void SaveBandVolumes()
		{
			if (this._bandVolumeByIndex.Count == 0)
			{
				return;
			}
			List<int> keys = new List<int>(this._bandVolumeByIndex.Keys);
			keys.Sort();
			StringBuilder builder = new StringBuilder();
			for (int i = 0; i < keys.Count; i++)
			{
				if (builder.Length > 0)
				{
					builder.Append(';');
				}
				builder.Append(keys[i].ToString(CultureInfo.InvariantCulture));
				builder.Append(':');
				builder.Append(this._bandVolumeByIndex[keys[i]].ToString(CultureInfo.InvariantCulture));
			}
			string text = builder.ToString();
			if (text == this._bandVolumeSavedText)
			{
				return;
			}
			Utils.SaveSetting(MainForm.BandVolumeSettingKey, text);
			this._bandVolumeSavedText = text;
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Diag("VOLUME BAND save " + text);
			}
		}

		/// <summary>
		/// 音量条一动就记进当前波段的格子。恢复波段音量时也会走到这里，
		/// 那时写进去的值和存档相同，等于一次自校验，不会把别的波段的数带过来。
		/// </summary>
		private void RememberCurrentBandVolume()
		{
			if (this.audioGainTrackBar == null)
			{
				return;
			}
			// 单位增益打开时音量条被禁用、增益本来就不生效，这时记下来的数没有意义。
			if (this.unityGainCheckBox != null && this.unityGainCheckBox.Checked)
			{
				return;
			}
			int index = this._activeBandIndex;
			if (index < 0 || index >= MainForm._bandPresets.Length)
			{
				return;
			}
			int volume = this.audioGainTrackBar.Value;
			int existing;
			if (this._bandVolumeByIndex.TryGetValue(index, out existing) && existing == volume)
			{
				return;
			}
			this._bandVolumeByIndex[index] = volume;
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Diag("VOLUME BAND idx=" + index + " value=" + volume + " action=remember");
			}
		}

		/// <summary>
		/// 换波段后恢复该波段自己的音量。第一次进某个波段时没有存档，就沿用当前值并登记下来：
		/// 「第一次进这个波段听到多大，它以后就是多大」，不凭空跳一下。
		/// 这里不单独播报——音量变化本身听得出来，插一句话只会打断波段名播报。
		/// </summary>
		private void RestoreBandVolumeForActiveBand()
		{
			if (this.audioGainTrackBar == null)
			{
				return;
			}
			// 全频段扫描期间不动音量：三十二段各恢复一次，会把"第一次进这个波段听到多大"
			// 全部写成开扫时那一个数（因为扫描全程没有人动过音量条），
			// 而且每段都往配置里存一次。这一段本来全程静音，也不需要恢复。
			if (this._sweepActive)
			{
				return;
			}
			if (this.unityGainCheckBox != null && this.unityGainCheckBox.Checked)
			{
				return;
			}
			int index = this._activeBandIndex;
			if (index < 0 || index >= MainForm._bandPresets.Length)
			{
				return;
			}
			int volume;
			if (this._bandVolumeByIndex.TryGetValue(index, out volume))
			{
				if (volume >= this.audioGainTrackBar.Minimum && volume <= this.audioGainTrackBar.Maximum)
				{
					// 走控件而不是直接写流控：ValueChanged 里还有静音判定、提示文本、
					// 以及 ApplyAudioGainForCurrentDetector 那一路，绕过去就只改了半边。
					this.audioGainTrackBar.Value = volume;
				}
				if (this._accessibilityAnnouncer != null)
				{
					this._accessibilityAnnouncer.Diag("VOLUME BAND idx=" + index + " value=" + this.audioGainTrackBar.Value + " action=restore");
				}
			}
			else
			{
				this._bandVolumeByIndex[index] = this.audioGainTrackBar.Value;
				if (this._accessibilityAnnouncer != null)
				{
					this._accessibilityAnnouncer.Diag("VOLUME BAND idx=" + index + " value=" + this.audioGainTrackBar.Value + " action=inherit");
				}
			}
			this.SaveBandVolumes();
		}
	}
}
