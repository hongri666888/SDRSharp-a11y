using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// Shift+E：把当前全部参数存成一份文本快照，落在程序目录的"设置快照"文件夹里。
		///
		/// 做这个是因为 F2 和 Ctrl+F2 都是"念完就没了"：想对比改之前和改之后，
		/// 或者想记下某个波段调好的那套参数，读屏用户只能凭耳朵记，记不住就得重念一遍再心算。
		/// 信号列表早就能按 Ctrl+Shift+E 落盘，设置这一块一直是空的，属于同一类不对称。
		///
		/// 内容取自和 Ctrl+F2 完全相同的两个入口（波段态 / 模式态），
		/// 不另算一套，避免"念出来的"和"存下来的"打架。
		/// 每次按都新增一个文件：文件名带秒，同一秒内重名时再补序号，不需要"要不要覆盖"这种判断题。
		/// </summary>
		private void ExportSettingsForKeyboard()
		{
			DateTime now = DateTime.Now;
			string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "设置快照");
			string path = Path.Combine(directory, "设置-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt");
			// 同名时加序号：按住快捷键一秒内能按出好几下，文件名只有秒就会互相覆盖。
			path = MainForm.MakeUniqueFilePath(path);
			string body;
			try
			{
				body = this.BuildSettingsSnapshotText(now);
			}
			catch (Exception ex)
			{
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("SNAPSHOT build fail ex=" + ex.GetType().Name + " msg=" + ex.Message);
				}
				this._accessibilityAnnouncer.Announce("设置快照生成失败，读不到当前参数", false);
				return;
			}
			try
			{
				System.IO.Directory.CreateDirectory(directory);
				// 带 BOM，理由同信号列表：这份文件大概率用记事本打开，也要能粘进 Excel。
				File.WriteAllText(path, body, new UTF8Encoding(true));
			}
			catch (Exception ex)
			{
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("SNAPSHOT fail path=" + path + " ex=" + ex.GetType().Name + " msg=" + ex.Message);
				}
				this._accessibilityAnnouncer.Announce("保存失败，写不进设置快照文件夹", false);
				return;
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				string modeText = (this._vfo != null) ? this._vfo.DetectorType.ToString() : "none";
				this._accessibilityAnnouncer.Diag("SNAPSHOT ok path=" + path + " band=" + this._activeBandIndex
					+ " mode=" + modeText + " bytes=" + body.Length);
			}
			string where = this.OnceHint("snapshot-path", "，存在程序目录的设置快照文件夹里");
			this._accessibilityAnnouncer.Announce("已保存当前设置，时间 " + now.Hour + " 点 " + now.Minute + " 分" + where, false);
		}

		/// <summary>
		/// 快照正文。分节写，每节自带标题：这份文件是给人一条条照着调回去用的，
		/// 密密麻麻一行反而要找半天。字段顺序与 Ctrl+F2 的播报顺序一致，听惯了的能直接对上。
		///
		/// 先 SaveCurrentBandState：界面上的值可能还没写回波段格子，
		/// 直接取格子会读到上一次的设置，存下来就是错的。
		/// </summary>
		private string BuildSettingsSnapshotText(DateTime now)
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
			StringBuilder builder = new StringBuilder();
			builder.Append("# SDR# 设置快照\r\n");
			builder.Append("# 导出时间：").Append(now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("\r\n");
			builder.Append("# 说明：本文件记录导出那一刻的全部参数，改乱了可以照着逐条调回去。\r\n");
			builder.Append("# 这个文件不会被程序读取，只是给人看的记录，可以直接删。\r\n");
			builder.Append("\r\n");

			builder.Append("[频率与波段]\r\n");
			builder.Append("频率：").Append(MainForm.FormatFrequencyForFile(this.Frequency)).Append("\r\n");
			builder.Append("波段：").Append(band).Append("\r\n");
			builder.Append("解调：").Append(this.DescribeDemodulator()).Append("\r\n");
			builder.Append("\r\n");

			// 频率校正跟着波段和模式走，这里写的是"本波段本模式"这一格的数，
			// 不是全机共用值；事后照着文件逐条调回去时才不会漏掉它。
			builder.Append("[频率校正]\r\n");
			builder.Append("PPM：").Append(this._ppmCorrection).Append("\r\n");
			if (this._ppmCorrection != 0)
			{
				long shift = (long)Math.Round((double)this.Frequency * (double)Math.Abs(this._ppmCorrection) / 1000000.0);
				builder.Append("硬件位移：").Append(this._ppmCorrection > 0 ? "下压 " : "上抬 ").Append(MainForm.FormatPpmShift(shift)).Append("\r\n");
			}
			builder.Append("\r\n");

			builder.Append("[滤波器]\r\n");
			builder.Append("类型：").Append(this.DescribeFilterTypeName(state[2])).Append("\r\n");
			builder.Append("阶数：").Append(state[1]).Append("\r\n");
			builder.Append("带宽：").Append(MainForm.FormatBandwidth(state[0])).Append("\r\n");
			builder.Append("\r\n");

			builder.Append("[静噪]\r\n");
			builder.Append("开关：").Append(state[4] == 1 ? "开" : "关").Append("\r\n");
			builder.Append("阈值：").Append(state[3]).Append("\r\n");
			builder.Append("\r\n");

			builder.Append("[自动增益]\r\n");
			builder.Append("开关：").Append(state[9] == 1 ? "开" : "关").Append("\r\n");
			if (state[9] == 1)
			{
				// 门限单独写出来：界面上那个刻度不是门限，差 60 分贝，事后看文件时最容易搞混的正是这一点。
				builder.Append("阈值：").Append(state[14]).Append(" 刻度（门限 ")
					.Append(state[14] + MainForm.AgcThresholdOffsetDb).Append(" 分贝满刻度）\r\n");
				builder.Append("衰减：").Append(state[15]).Append(" 毫秒\r\n");
				builder.Append("斜率：").Append(state[16]).Append("\r\n");
				builder.Append("挂起：").Append(state[17] == 1 ? "开" : "关").Append("\r\n");
			}
			builder.Append("\r\n");

			builder.Append("[其他]\r\n");
			builder.Append("对齐网格：").Append(state[6] == 1 ? "开" : "关").Append("\r\n");
			builder.Append("步进：").Append(this.DescribeStepSizeByIndex(state[7])).Append("\r\n");
			builder.Append("单增益：").Append(state[8] == 1 ? "开" : "关").Append("\r\n");
			builder.Append("同步检波：").Append(state[10] == 1 ? "开" : "关").Append("\r\n");
			builder.Append("抗衰落：").Append(state[11] == 1 ? "开" : "关").Append("\r\n");
			builder.Append("立体声：").Append(state[12] == 1 ? "开" : "关").Append("\r\n");
			builder.Append("音频滤波：").Append(state[13] == 1 ? "开" : "关").Append("\r\n");
			// 等幅报音调只对 CW 有意义，其他模式写进去会让人以为有个能调的旋钮在那儿。
			if (this._vfo != null && this._vfo.DetectorType == SDRSharp.Radio.DetectorType.CW)
			{
				builder.Append("等幅报音调：").Append(MainForm.FormatCwTone(state[5])).Append("\r\n");
			}
			return builder.ToString();
		}
	}
}
