using SDRSharp.Radio;
using System;
using System.Text;
using System.Windows.Forms;

namespace SDRSharp
{
	public partial class MainForm
	{
		/// <summary>
		/// 收藏列表是否处于浏览状态。与信号列表一样，是一层"软焦点"：
		/// 不移动真实焦点、不往 Tab 序里加停留点，靠 F5 进出。
		/// </summary>
		private bool _favoriteListActive;

		/// <summary>收藏列表里的光标位置，始终指向 _favoriteStations 的下标。</summary>
		private int _favoriteListCursor;

		/// <summary>
		/// F5：把已收藏的电台列成一个可浏览的清单。
		///
		/// 做这个东西的原因是"不对称"：信号列表早就有一套完整的浏览界面
		/// （上下键、Home/End、空格调谐、Escape 退出），而收藏只能靠逗号句号
		/// 一条一条摸过去。收藏攒到二十个，想找其中一个只能一路按过去听播报，
		/// 每按一次还要真的把电台跳走再跳回来，对读屏用户是很重的操作。
		///
		/// 这里刻意不复制数据快照：收藏是用户自己存的静态清单，不像频谱那样每
		/// 二十毫秒换一帧，直接读 _favoriteStations 就够，也不会出现"列表里的频率
		/// 和实际收藏不一致"这种事。
		/// </summary>
		private void ToggleFavoriteList()
		{
			if (this._favoriteListActive)
			{
				this.ExitFavoriteList();
				return;
			}
			if (this._scanActive)
			{
				this._accessibilityAnnouncer.Announce("扫描进行中，请先按 Escape 或 F9 结束扫描", false);
				return;
			}
			// 四个读屏区抢同一批方向键，进入一个必须退出其余三个。
			// 用不播报的重载：紧接着就播"收藏列表，共几个"，不能先念一句"已退出频谱区"。
			if (this._spectrumReaderActive)
			{
				this.ExitSpectrumReader(false);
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
			int count = this._favoriteStations.Count;
			if (count == 0)
			{
				// 空列表不进浏览状态：进去之后每个方向键都只能念"没有收藏"，
				// 不如直接说清楚下一步该按什么。
				this._accessibilityAnnouncer.Announce("收藏列表为空，先用 Ctrl 加 Shift 加 S 收藏当前频率", false);
				return;
			}
			// 打开时把光标落在当前频率上：从 97.6 按 F5，多半就是想看"我在收藏里的哪一条"。
			// 当前频率不在收藏里才归零，避免每次都从第一条开始翻。
			int index = this.FindFavoriteIndex(this.Frequency);
			this._favoriteListCursor = (index >= 0) ? index : 0;
			this._favoriteListActive = true;
			StringBuilder stringBuilder = new StringBuilder();
			// 光标文案本身就带“第 N 个，共 M 个”，开头不再重复一遍总数。
			stringBuilder.Append("收藏列表，").Append(this.BuildFavoriteListCursorText());
			stringBuilder.Append(this.OnceHint("favorite-list", "。上下键浏览，Home 和 End 到两端，空格调到此处，Delete 删除这一条，F1 听快捷键，Escape 退出"));
			this._accessibilityAnnouncer.Announce(stringBuilder.ToString(), false);
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("FAVORITE LIST open count=" + count + " cursor=" + (this._favoriteListCursor + 1) + " matched=" + ((index >= 0) ? "1" : "0"));
			}
		}

		/// <summary>退出收藏列表。光标一并归零，下次进来重新按当前频率定位。</summary>
		private void ExitFavoriteList(bool announce = true)
		{
			if (!this._favoriteListActive)
			{
				return;
			}
			this._favoriteListActive = false;
			this._favoriteListCursor = 0;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("FAVORITE LIST close count=" + this._favoriteStations.Count);
			}
			if (announce)
			{
				this._accessibilityAnnouncer.Announce("已退出收藏列表", false);
			}
		}

		/// <summary>一条收藏的念法：频率、解调模式、带宽。和跳转播报的前半段同一口径。</summary>
		private string DescribeFavoriteListEntry(int index)
		{
			if (index < 0 || index >= this._favoriteStations.Count)
			{
				return string.Empty;
			}
			MainForm.FavoriteStation station = this._favoriteStations[index];
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.Append(this._accessibilityAnnouncer.FormatFrequency(station.Frequency));
			if (station.HasMode)
			{
				stringBuilder.Append('，').Append(this.DescribeDetectorType(station.Mode));
			}
			if (station.State != null && station.State.Length > 0 && station.State[0] > 0)
			{
				stringBuilder.Append('，').Append(MainForm.FormatBandwidth(station.State[0]));
			}
			return stringBuilder.ToString();
		}

		private string BuildFavoriteListCursorText()
		{
			return "第 " + (this._favoriteListCursor + 1) + " 个，共 " + this._favoriteStations.Count + " 个，" + this.DescribeFavoriteListEntry(this._favoriteListCursor);
		}

		/// <summary>
		/// 上下键移动光标。与信号列表一致：到两端不循环。
		/// 循环会让"第 1 个"和"第 20 个"听起来只差一个数，盲人分不清到底绕回去了没有。
		/// </summary>
		private void MoveFavoriteListCursor(int direction)
		{
			int count = this._favoriteStations.Count;
			if (count == 0)
			{
				this._accessibilityAnnouncer.Announce("收藏列表已空", false);
				return;
			}
			int cursor = this._favoriteListCursor + direction;
			if (cursor < 0)
			{
				this._favoriteListCursor = 0;
				this._accessibilityAnnouncer.Announce("已到列表开头，第 1 个，共 " + count + " 个，" + this.DescribeFavoriteListEntry(0), false);
				return;
			}
			if (cursor >= count)
			{
				this._favoriteListCursor = count - 1;
				this._accessibilityAnnouncer.Announce("已到列表末尾，第 " + count + " 个，共 " + count + " 个，" + this.DescribeFavoriteListEntry(count - 1), false);
				return;
			}
			this._favoriteListCursor = cursor;
			// 方向键延后送出，避开读屏软件把方向键的即时处理当成语音中断，与信号列表同款。
			this._accessibilityAnnouncer.AnnounceDelayed(this.BuildFavoriteListCursorText(), MainForm.SpectrumKeyDelayMs);
		}

		private void JumpFavoriteListEdge(bool toLast)
		{
			int count = this._favoriteStations.Count;
			if (count == 0)
			{
				this._accessibilityAnnouncer.Announce("收藏列表已空", false);
				return;
			}
			this._favoriteListCursor = toLast ? (count - 1) : 0;
			this._accessibilityAnnouncer.Announce(this.BuildFavoriteListCursorText(), false);
		}

		/// <summary>
		/// 空格：把电台调到光标所在的这一条。
		/// 走 TuneToFavoriteStation，和逗号句号跳转共用同一条已经验证过的通路
		/// （落频率、切模式、补波段归属、套设置快照、再落一次频率），
		/// 不在这里另写一份，否则两边的行为迟早会分叉。
		/// </summary>
		private void TuneToFavoriteListCursor()
		{
			int count = this._favoriteStations.Count;
			if (count == 0)
			{
				this._accessibilityAnnouncer.Announce("收藏列表已空", false);
				return;
			}
			if (this._favoriteListCursor < 0 || this._favoriteListCursor >= count)
			{
				this._favoriteListCursor = 0;
			}
			this.TuneToFavoriteStation(this._favoriteListCursor, count, "list");
		}

		/// <summary>
		/// Delete：删除光标所在的这一条。
		/// 与 Ctrl+Shift+Delete 的区别是有意的：那个按"当前收听频率"匹配，
		/// 这个按"你在列表里指着哪一条"匹配。在列表里看着某一行按删除，
		/// 想删的就是那一行，和电台现在停在哪无关。
		/// </summary>
		private void RemoveFavoriteListCursor()
		{
			int count = this._favoriteStations.Count;
			if (count == 0)
			{
				this._accessibilityAnnouncer.Announce("收藏列表已空", false);
				return;
			}
			if (this._favoriteListCursor < 0 || this._favoriteListCursor >= count)
			{
				this._favoriteListCursor = 0;
			}
			int index = this._favoriteListCursor;
			MainForm.FavoriteStation removed = this._favoriteStations[index];
			string shown = this._accessibilityAnnouncer.FormatFrequency(removed.Frequency);
			this._favoriteStations.RemoveAt(index);
			this.SaveFavoriteStations();
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("FAVORITE LIST delete freq=" + removed.Frequency + " index=" + (index + 1) + " remain=" + this._favoriteStations.Count);
			}
			if (this._favoriteStations.Count == 0)
			{
				this.ExitFavoriteList(false);
				this._accessibilityAnnouncer.Announce("已删除 " + shown + "，收藏列表已空", false);
				return;
			}
			// 删掉第 N 条之后，原来第 N+1 条顶上来了，光标停在原位正好指向它；
			// 只有删的是最后一条时才需要往回退一格。
			if (this._favoriteListCursor >= this._favoriteStations.Count)
			{
				this._favoriteListCursor = this._favoriteStations.Count - 1;
			}
			this._accessibilityAnnouncer.Announce("已删除 " + shown + "，剩余 " + this._favoriteStations.Count + " 个，" + this.BuildFavoriteListCursorText(), false);
		}

		/// <summary>
		/// 收藏增删之后把光标对回那条记录。
		/// 添加会触发按频率重排，删除会让后面的条目整体前移；不同步的话，
		/// 列表里显示的第 3 条会突然变成第 4 条，而用户听到的序号还是旧的。
		/// 只在列表打开时生效，平时一次判断就返回。
		/// </summary>
		private void SyncFavoriteListCursorForFrequency(long frequency)
		{
			if (!this._favoriteListActive)
			{
				return;
			}
			int index = this.FindFavoriteIndex(frequency);
			this._favoriteListCursor = (index >= 0) ? index : 0;
			if (this._favoriteStations.Count == 0)
			{
				this.ExitFavoriteList(false);
			}
		}
	}
}
