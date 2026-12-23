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

		// 换波段恢复前端策略时，从直采波段切到正交波段要等调谐线程真正改完频率、
		// RTL 面板把「调谐器可用」勾选框重新启用之后才能设得进去（见 TryRestore 注释）。
		// 失败就每 50 毫秒重试一次，最多 20 次（约 1 秒），超过就放弃并留诊断日志。
		private const int FrontendRestoreMaxAttempts = 20;
		private const int FrontendRestoreRetryIntervalMs = 50;
		private int _frontendRestoreToken;
		private int _frontendRestoreAttempt;
		private int _frontendRestorePendingIndex = -1;
		private System.Windows.Forms.Timer _frontendRestoreTimer;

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
			// 这个波段的前端恢复还在重试路上（刚跨进正交波段、面板还没启用），
			// 现在读到的只是半路状态，别拿它覆盖已存好的档位。
			if (this._frontendRestorePendingIndex == index)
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
				if (frontend.TryGetGainTenthsDb(out current, out failureReason))
				{
					gainTenthsDb = current;
				}
				else
				{
					// 读不到当前增益（直采时调谐器被旁路，面板把增益锁住）时不能拿 0 当读数：
					// 12-23 实测业余 23 厘米存好的 254 就是这样被刷成 0 的。有旧值就沿用旧值。
					BandFrontendState rememberedGain;
					if (this._bandFrontendByIndex.TryGetValue(index, out rememberedGain))
					{
						gainTenthsDb = rememberedGain.GainTenthsDb;
					}
				}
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
		/// 时机上不能只试一次：真正改设备频率的是调谐线程（每毫秒一次），跨过 24 兆赫时
		/// RTL 面板还要等它那条界面更新把「调谐器可用」置回来；当场就设会被面板以
		/// 「现在是直接采样」拒掉（12-23 实测 22:34:45 从短波进业余 23 厘米就是这样：
		/// 恢复静默失败，离开波段时快照读不到增益、把已存的 254 刷成 0）。
		/// 所以没做成时每 50 毫秒重试，最多约 1 秒；期间换了波段就作废重来。
		/// </summary>
		private void RestoreBandFrontendStateForActiveBand()
		{
			this._frontendRestoreToken++;
			this.StopFrontendRestoreRetryTimer();
			this.TryRestoreBandFrontendStateForActiveBand(this._frontendRestoreToken, 0);
		}

		private void TryRestoreBandFrontendStateForActiveBand(int token, int attempt)
		{
			if (token != this._frontendRestoreToken)
			{
				return;
			}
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
			// 目标波段是否该走正交采样（调谐器工作）。直采波段调谐器被旁路，设不进去也不算错。
			bool quadratureTarget = this.DescribeSamplingMode() == "正交采样";
			string failureReason;
			BandFrontendState state;
			if (this._bandFrontendByIndex.TryGetValue(index, out state))
			{
				if (state.TunerAgc != 0)
				{
					if (frontend.TrySetTunerAgc(true, out failureReason))
					{
						this._frontendRestorePendingIndex = -1;
						this.DiagFrontendBand("FRONTEND BAND idx=" + index + " agc=1 action=restore" + (attempt > 0 ? " try=" + attempt : string.Empty));
					}
					else if (this.ScheduleFrontendRestoreRetry(token, index, attempt, quadratureTarget))
					{
						return;
					}
					else
					{
						this._frontendRestorePendingIndex = -1;
						this.DiagFrontendBand("FRONTEND BAND idx=" + index + " agc=1 action=restore-skip reason=" + failureReason);
					}
				}
				else
				{
					int actual;
					if (frontend.TrySetTunerAgc(false, out failureReason)
						&& frontend.TrySetGainTenthsDb(state.GainTenthsDb, out actual, out failureReason))
					{
						this._frontendRestorePendingIndex = -1;
						this.DiagFrontendBand("FRONTEND BAND idx=" + index + " agc=0 gain_db10=" + actual + " action=restore" + (attempt > 0 ? " try=" + attempt : string.Empty));
					}
					else if (this.ScheduleFrontendRestoreRetry(token, index, attempt, quadratureTarget))
					{
						return;
					}
					else
					{
						this._frontendRestorePendingIndex = -1;
						this.DiagFrontendBand("FRONTEND BAND idx=" + index + " agc=0 gain_db10=" + state.GainTenthsDb + " action=restore-skip reason=" + failureReason);
					}
				}
			}
			else
			{
				bool agc;
				if (!frontend.TryGetTunerAgc(out agc, out failureReason))
				{
					if (this.ScheduleFrontendRestoreRetry(token, index, attempt, quadratureTarget))
					{
						return;
					}
					this._frontendRestorePendingIndex = -1;
					return;
				}
				int gainTenthsDb = 0;
				if (!agc && !frontend.TryGetGainTenthsDb(out gainTenthsDb, out failureReason))
				{
					// 正交波段读不到增益多半是刚跨过 24 兆赫、面板还没启用；别急着登记 0，
					// 否则以后每次进这个波段都被恢复成 0 dB。
					if (this.ScheduleFrontendRestoreRetry(token, index, attempt, quadratureTarget))
					{
						return;
					}
					gainTenthsDb = 0;
				}
				this._frontendRestorePendingIndex = -1;
				this._bandFrontendByIndex[index] = new BandFrontendState { TunerAgc = agc ? 1 : 0, GainTenthsDb = gainTenthsDb };
				this.DiagFrontendBand("FRONTEND BAND idx=" + index + " agc=" + (agc ? 1 : 0) + " gain_db10=" + gainTenthsDb + " action=inherit");
			}
			this.SaveBandFrontendStates();
		}

		/// <summary>还有重试额度、且目标波段确实是正交采样（面板稍后会启用调谐器）→ 排下一次重试。</summary>
		private bool ScheduleFrontendRestoreRetry(int token, int index, int attempt, bool quadratureTarget)
		{
			if (!quadratureTarget || attempt >= FrontendRestoreMaxAttempts || token != this._frontendRestoreToken)
			{
				return false;
			}
			this._frontendRestoreAttempt = attempt + 1;
			this._frontendRestorePendingIndex = index;
			if (this._frontendRestoreTimer == null)
			{
				this._frontendRestoreTimer = new System.Windows.Forms.Timer();
				this._frontendRestoreTimer.Interval = FrontendRestoreRetryIntervalMs;
				this._frontendRestoreTimer.Tick += this.FrontendRestoreRetryTick;
			}
			this._frontendRestoreTimer.Stop();
			this._frontendRestoreTimer.Start();
			return true;
		}

		private void FrontendRestoreRetryTick(object sender, EventArgs e)
		{
			if (this._frontendRestoreTimer != null)
			{
				this._frontendRestoreTimer.Stop();
			}
			this.TryRestoreBandFrontendStateForActiveBand(this._frontendRestoreToken, this._frontendRestoreAttempt);
		}

		private void StopFrontendRestoreRetryTimer()
		{
			if (this._frontendRestoreTimer != null)
			{
				this._frontendRestoreTimer.Stop();
			}
			this._frontendRestoreAttempt = 0;
			this._frontendRestorePendingIndex = -1;
		}

		private void DiagFrontendBand(string message)
		{
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Diag(message);
			}
		}

		/// <summary>
		/// F2 状态摘要里的射频增益读数。只在 RTL 正交采样（调谐器在工作）时给：
		/// 24 兆赫以下直采，调谐器被旁路，增益根本调不动，念了会让人以为它生效；
		/// 其他前端没有绝对增益接口，同样不念。AGC 开着念「射频自动增益」，
		/// 关着念当前档位的实际增益，格式与增益快捷键那一声一致（如「射频增益 32点8 分贝」）。
		/// 盲人看不到设备面板里的增益滑块，改完增益只能靠这里核对。
		/// </summary>
		private string DescribeFrontendGainForStatus()
		{
			if (this.DescribeSamplingMode() != "正交采样")
			{
				return null;
			}
			IFrontendGainAbsoluteControl frontend = this._frontendController as IFrontendGainAbsoluteControl;
			if (frontend == null)
			{
				return null;
			}
			string failureReason;
			bool agc;
			if (!frontend.TryGetTunerAgc(out agc, out failureReason))
			{
				return null;
			}
			if (agc)
			{
				return "射频自动增益";
			}
			int gainTenthsDb;
			if (!frontend.TryGetGainTenthsDb(out gainTenthsDb, out failureReason))
			{
				return null;
			}
			string gainText = (gainTenthsDb / 10.0).ToString("0.#", CultureInfo.InvariantCulture).Replace(".", "点");
			return "射频增益 " + gainText + " 分贝";
		}
	}
}
