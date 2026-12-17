using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SDRSharp.Common;
using SDRSharp.Radio;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// 按波段记忆 RTL 前端一整套策略：调谐器 AGC 开/关 + 手动射频增益（0.1 dB）。
		/// 音量、PPM、带宽/静噪/DSP 自动增益都按波段记，唯独前端三个旋钮是全局单值。
		/// 这里让每个波段固定自己的「AGC 开关 + 增益」，进波段一次性恢复。
		/// 只在正交采样时生效；直采调谐器被旁路，恢复失败静默跳过。
		/// </summary>
		private const string BandFrontendSettingKey = "A11y.BandFrontend";
		private const string LegacyBandFrontendGainSettingKey = "A11y.BandFrontendGain";

		private struct BandFrontendState
		{
			public int TunerAgc;      // 0 = 关，1 = 开
			public int GainTenthsDb;  // 0.1 dB；AGC 开时无意义但照存
		}

		private readonly Dictionary<int, BandFrontendState> _bandFrontendByIndex = new Dictionary<int, BandFrontendState>();
		private string _bandFrontendSavedText = string.Empty;

		/// <summary>
		/// 配置形如 "0:0:245;16:1:180"，含义是「波段序号:调谐器AGC开/关:十分之一分贝」。
		/// 认不出的项单独跳过，不因为一条坏数据整份放弃。旧版只有增益
		/// （A11y.BandFrontendGain，格式 "0:245"）时按 AGC 关补进来，不丢已调好的增益。
		/// </summary>
		private void LoadBandFrontendStates()
		{
			this._bandFrontendByIndex.Clear();
			string text = Utils.GetStringSetting(MainForm.BandFrontendSettingKey, string.Empty);
			if (string.IsNullOrEmpty(text))
			{
				// 旧版只记增益，能存下增益时 AGC 必是关着，所以按关补。
				text = Utils.GetStringSetting(MainForm.LegacyBandFrontendGainSettingKey, string.Empty);
				this._bandFrontendSavedText = string.Empty; // 旧格式与统一格式不同，强制首存
			}
			else
			{
				this._bandFrontendSavedText = text;
			}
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
				int bandIndex;
				int agc;
				int gainTenthsDb;
				if (parts.Length == 2)
				{
					// 旧格式：波段:增益（AGC 关）
					if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out bandIndex)
						|| !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out gainTenthsDb))
					{
						continue;
					}
					agc = 0;
				}
				else if (parts.Length == 3)
				{
					if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out bandIndex)
						|| !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out agc)
						|| !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out gainTenthsDb))
					{
						continue;
					}
				}
				else
				{
					continue;
				}
				if (bandIndex < 0 || bandIndex >= MainForm._bandPresets.Length || gainTenthsDb < 0 || (agc != 0 && agc != 1))
				{
					continue;
				}
				this._bandFrontendByIndex[bandIndex] = new BandFrontendState { TunerAgc = agc, GainTenthsDb = gainTenthsDb };
			}
		}

		/// <summary>
		/// 只在内容真变了才写盘：换波段会调到这里，配置是整份 XML 重写，不做比较会白写。
		/// </summary>
		private void SaveBandFrontendStates()
		{
			if (this._bandFrontendByIndex.Count == 0)
			{
				return;
			}
			List<int> keys = new List<int>(this._bandFrontendByIndex.Keys);
			keys.Sort();
			StringBuilder builder = new StringBuilder();
			for (int i = 0; i < keys.Count; i++)
			{
				if (builder.Length > 0)
				{
					builder.Append(';');
				}
				BandFrontendState state = this._bandFrontendByIndex[keys[i]];
				builder.Append(keys[i].ToString(CultureInfo.InvariantCulture));
				builder.Append(':');
				builder.Append(state.TunerAgc.ToString(CultureInfo.InvariantCulture));
				builder.Append(':');
				builder.Append(state.GainTenthsDb.ToString(CultureInfo.InvariantCulture));
			}
			string text = builder.ToString();
			if (text == this._bandFrontendSavedText)
			{
				return;
			}
			Utils.SaveSetting(MainForm.BandFrontendSettingKey, text);
			this._bandFrontendSavedText = text;
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Diag("FRONTEND BAND save " + text);
			}
		}

		/// <summary>
		/// 把当前设备的前端状态（AGC 开关 + 增益）快照进当前波段。
		/// 在「离开波段」前（切波段、快捷键跳模式波段）与按增益快捷键之后调用，
		/// 这样不管增益/AGC 是快捷键改的还是设备面板里改的，都能一起收进来。
		/// </summary>
		private void SnapshotCurrentBandFrontendState()
		{
			// 全频段扫描期间不快照：三十二段各记一次，等于把开扫时那一个状态写满所有波段。
			if (this._sweepActive)
			{
				return;
			}
			int index = this._activeBandIndex;
			if (index < 0 || index >= MainForm._bandPresets.Length)
			{
				return;
			}
			IFrontendGainAbsoluteControl frontend = this._frontendController as IFrontendGainAbsoluteControl;
			if (frontend == null)
			{
				return;
			}
			bool agc;
			string failureReason;
			if (!frontend.TryGetTunerAgc(out agc, out failureReason))
			{
				return;
			}
			int gainTenthsDb = 0;
			if (!agc)
			{
				int current;
				if (!frontend.TryGetGainTenthsDb(out current, out failureReason))
				{
					current = 0;
				}
				gainTenthsDb = current;
			}
			else
			{
				// AGC 开着时手动增益读不出来，但已记好的增益要保留：
				// 否则开着 AGC 切一次波段，就把之前调好的增益抹成 0。
				BandFrontendState remembered;
				if (this._bandFrontendByIndex.TryGetValue(index, out remembered))
				{
					gainTenthsDb = remembered.GainTenthsDb;
				}
			}
			BandFrontendState state = new BandFrontendState { TunerAgc = agc ? 1 : 0, GainTenthsDb = gainTenthsDb };
			BandFrontendState existing;
			if (this._bandFrontendByIndex.TryGetValue(index, out existing)
				&& existing.TunerAgc == state.TunerAgc
				&& existing.GainTenthsDb == state.GainTenthsDb)
			{
				return;
			}
			this._bandFrontendByIndex[index] = state;
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Diag("FRONTEND BAND idx=" + index + " agc=" + state.TunerAgc + " gain_db10=" + state.GainTenthsDb + " action=snapshot");
			}
			// 不在这里写盘：和音量一致，换波段时统一落盘，
			// 避免每按一下增益键都整份重写配置、拖慢连续调增益的响应。
		}

		/// <summary>
		/// 换波段后恢复该波段自己的前端策略。恢复顺序很关键：先定 AGC 开关，
		/// 再在 AGC 关时设增益——否则增益 setter 会撞上「自动增益已开启」被拒。
		/// 第一次进某波段没存档就沿用当前状态并登记，不凭空跳一下。这里不播报：
		/// 换波段本来就念波段名，恢复是静默动作。
		/// </summary>
		private void RestoreBandFrontendStateForActiveBand()
		{
			if (this._sweepActive)
			{
				return;
			}
			int index = this._activeBandIndex;
			if (index < 0 || index >= MainForm._bandPresets.Length)
			{
				return;
			}
			IFrontendGainAbsoluteControl frontend = this._frontendController as IFrontendGainAbsoluteControl;
			if (frontend == null)
			{
				return;
			}
			string failureReason;
			BandFrontendState state;
			if (this._bandFrontendByIndex.TryGetValue(index, out state))
			{
				if (state.TunerAgc != 0)
				{
					frontend.TrySetTunerAgc(true, out failureReason);
					if (this._accessibilityAnnouncer != null)
					{
						this._accessibilityAnnouncer.Diag("FRONTEND BAND idx=" + index + " agc=1 action=restore");
					}
				}
				else
				{
					if (frontend.TrySetTunerAgc(false, out failureReason))
					{
						int actual;
						frontend.TrySetGainTenthsDb(state.GainTenthsDb, out actual, out failureReason);
						if (this._accessibilityAnnouncer != null)
						{
							this._accessibilityAnnouncer.Diag("FRONTEND BAND idx=" + index + " agc=0 gain_db10=" + actual + " action=restore");
						}
					}
				}
			}
			else
			{
				bool agc;
				if (!frontend.TryGetTunerAgc(out agc, out failureReason))
				{
					return;
				}
				int gainTenthsDb = 0;
				if (!agc)
				{
					int current;
					if (!frontend.TryGetGainTenthsDb(out current, out failureReason))
					{
						current = 0;
					}
					gainTenthsDb = current;
				}
				this._bandFrontendByIndex[index] = new BandFrontendState { TunerAgc = agc ? 1 : 0, GainTenthsDb = gainTenthsDb };
				if (this._accessibilityAnnouncer != null)
				{
					this._accessibilityAnnouncer.Diag("FRONTEND BAND idx=" + index + " agc=" + (agc ? 1 : 0) + " gain_db10=" + gainTenthsDb + " action=inherit");
				}
			}
			this.SaveBandFrontendStates();
		}
	}
}
