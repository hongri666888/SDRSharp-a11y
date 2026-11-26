using System;
using System.Windows.Forms;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// 滤波器阶数的键盘调节。这个控件的量程是 10 到 9999、步进 10，
		/// 从下限按到上限要按将近一千次——所以粗调一次跨 100 阶，精调一次 10 阶，
		/// 和控件自己的步进对齐，不会调出 15 阶这种控件本身走不出来的值。
		///
		/// 和自动增益那两个参数不同，这里没有「开关没开」的门控：
		/// 阶数随时改都立刻作用到 VFO，改完下一次音频处理就按新阶数走。
		/// </summary>
		private const int FilterOrderCoarseStep = 100;

		/// <summary>精调步进，取控件自己的 Increment，保证调出来的值和鼠标点上下箭头一致。</summary>
		private const int FilterOrderFineStep = 10;

		/// <summary>
		/// 撞墙播报的防抖窗口。按住不放时 Windows 每 30 毫秒补发一次按键，
		/// 而这里没有自动增益那次用的全局防抖，重复播报会把读屏刷屏。
		/// 同方向 800 毫秒内重复撞墙直接静音，松手后再按照样出声。
		/// </summary>
		private const int FilterOrderWallRepeatMs = 800;

		private string _filterOrderWallKey;

		private DateTime _filterOrderWallAt;

		/// <summary>
		/// Ctrl+Shift 加 T / Y 粗调，Shift 加 T / Y 精调。T 在左取「增」，Y 在右取「减」，
		/// 和频率的上增下减、带宽的 Home 增 End 减是同一套方向约定。
		/// 不走元件自己的上下箭头：那需要先 Tab 到控件，读屏用户得数着 Tab 找过去，
		/// 而阶数恰恰是「一边听一边微调」的参数。
		/// </summary>
		private void AdjustFilterOrderForKeyboard(int direction, bool fine)
		{
			NumericUpDown control = this.filterOrderNumericUpDown;
			if (control == null || this._vfo == null)
			{
				this._accessibilityAnnouncer.Announce("滤波器阶数不可用", false);
				return;
			}
			int step = fine ? MainForm.FilterOrderFineStep : MainForm.FilterOrderCoarseStep;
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
				// 走控件赋值而不是直接写 _vfo.FilterOrder：
				// ValueChanged 里还有 NotifyPropertyChanged 那条链，绕过它只改了半边。
				control.Value = next;
			}
			bool atWall = (next == current);
			string text = "滤波器阶数 " + next + " 阶";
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
			else
			{
				string hint = this.OnceHint("filter-order", "。阶数越大滤波越陡，越费处理器");
				if (hint != null)
				{
					text += hint;
				}
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("SHORTCUT FILTER order=" + next + " dir=" + direction
					+ " fine=" + (fine ? "1" : "0") + " step=" + step);
			}
			if (atWall)
			{
				string wallKey = "order:" + direction;
				bool repeated = (this._filterOrderWallKey == wallKey)
					&& ((DateTime.Now - this._filterOrderWallAt).TotalMilliseconds < (double)MainForm.FilterOrderWallRepeatMs);
				this._filterOrderWallKey = wallKey;
				this._filterOrderWallAt = DateTime.Now;
				if (repeated)
				{
					return;
				}
			}
			else
			{
				this._filterOrderWallKey = null;
			}
			this._accessibilityAnnouncer.Announce(text, true);
		}
	}
}
