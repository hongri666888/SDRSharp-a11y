using SDRSharp.Radio;
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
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
		/// 收藏列表的排序方式（1.8.59）。默认按频率升序，与收藏文件的顺序、逗号句号的跳转顺序一致；
		/// 按名字时没起名的排最后。只影响内存里这张表的顺序，退出列表即复位成按频率。
		/// </summary>
		private enum FavoriteSort
		{
			Frequency,
			Name
		}

		private MainForm.FavoriteSort _favoriteSort = MainForm.FavoriteSort.Frequency;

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
			// 巡听试听阶段也是：频率在自动跳，进列表之后空格会调到「已失效」的位置。
			if (this._tourListening)
			{
				this._accessibilityAnnouncer.Announce("巡听进行中，请先按 F9 或 Escape 结束巡听", false);
				return;
			}
			// 四个读屏区抢同一批方向键，进入一个必须退出其余三个。
			// 用不播报的重载：紧接着就播"收藏列表，共几个"，不能先念一句"已退出"。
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
			stringBuilder.Append(this.OnceHint("favorite-list", "。上下键浏览，Home 和 End 到两端，空格调到此处，Delete 删除这一条，N 起名字，L 切换排序，E 导出，I 导入，F1 听快捷键，Escape 退出"));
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
			// 退出即复位成按频率：Ctrl 加 Shift 加逗号句号按频率找下一个台，靠的就是这个顺序；
			// 留着按名字的序，跳转会在名字序里找「比当前大的第一个」，跳到哪儿就不确定了。
			if (this._favoriteSort != MainForm.FavoriteSort.Frequency)
			{
				this._favoriteSort = MainForm.FavoriteSort.Frequency;
				this.SortFavoriteStations();
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("FAVORITE LIST close count=" + this._favoriteStations.Count);
			}
			if (announce)
			{
				this._accessibilityAnnouncer.Announce("已退出", false);
			}
		}

		/// <summary>一条收藏的念法：台名、频率、解调模式、带宽。和跳转播报的前半段同一口径。</summary>
		private string DescribeFavoriteListEntry(int index)
		{
			if (index < 0 || index >= this._favoriteStations.Count)
			{
				return string.Empty;
			}
			MainForm.FavoriteStation station = this._favoriteStations[index];
			StringBuilder stringBuilder = new StringBuilder();
			// 名字排在最前：收藏攒多以后人靠名字认台，不靠频率。
			if (!string.IsNullOrEmpty(station.Name))
			{
				stringBuilder.Append(station.Name).Append('，');
			}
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
			string shown = MainForm.DescribeFavoriteTitle(removed.Name, this._accessibilityAnnouncer.FormatFrequency(removed.Frequency));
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

		/// <summary>
		/// 裸 N：给收藏起名字或写备注。
		/// 在收藏列表里改的是光标那一条；在其他地方改的是当前频率那一条，
		/// 当前频率还没收藏就先按老路径收藏一条再起名，一步做完。
		///
		/// FavoriteStation 是结构体：直接写 _favoriteStations[i].Name = x 编不过，
		/// 改局部副本又是静默无效，只能「取出—改—放回」，和波段状态那边同一个道理。
		/// </summary>
		private void NameFavoriteStationForKeyboard()
		{
			int index;
			if (this._favoriteListActive && this._favoriteStations.Count > 0)
			{
				if (this._favoriteListCursor < 0 || this._favoriteListCursor >= this._favoriteStations.Count)
				{
					this._favoriteListCursor = 0;
				}
				index = this._favoriteListCursor;
			}
			else
			{
				long frequency = this.Frequency;
				index = this.FindFavoriteIndex(frequency);
				if (index < 0)
				{
					// 没收藏过就先收藏：命名必须有落点。「先按 S 再来一次」是两步操作，
					// 而按 N 的意图很明确，就是给现在这个台起个名字。
					this.AddFavoriteStationForKeyboard();
					// 收藏会按频率重排，必须按频率重新定位，不能沿用刚才算出的下标。
					index = this.FindFavoriteIndex(frequency);
					if (index < 0)
					{
						this._accessibilityAnnouncer.Announce("无法命名，收藏没有建立成功", false);
						return;
					}
				}
			}
			MainForm.FavoriteStation station = this._favoriteStations[index];
			string shown = this._accessibilityAnnouncer.FormatFrequency(station.Frequency);
			string before = string.IsNullOrEmpty(station.Name) ? string.Empty : station.Name;
			string input;
			using (FavoriteNameDialog dialog = new FavoriteNameDialog(shown, before))
			{
				if (dialog.ShowDialog(this) != DialogResult.OK)
				{
					// 取消也要出声：彻底安静只会让人以为按键没生效。
					this._accessibilityAnnouncer.Announce("已取消，名字未改变", false);
					return;
				}
				input = dialog.FavoriteName;
			}
			string name = (input == null) ? string.Empty : input.Trim();
			if (name.Length == 0)
			{
				if (before.Length == 0)
				{
					this._accessibilityAnnouncer.Announce(shown + " 还没有名字，无需删除", false);
					return;
				}
				station.Name = string.Empty;
				this._favoriteStations[index] = station;
				this.SaveFavoriteStations();
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("FAVORITE NAME freq=" + station.Frequency + " result=cleared was=" + before);
				}
				this._accessibilityAnnouncer.Announce("已删除 " + shown + " 的名字", false);
				return;
			}
			station.Name = name;
			this._favoriteStations[index] = station;
			this.SaveFavoriteStations();
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("FAVORITE NAME freq=" + station.Frequency + " result=set name=" + name + " index=" + (index + 1) + "/" + this._favoriteStations.Count);
			}
			// 在列表里改完，序号和相邻关系都没动，回一句完整的光标文案最省事。
			string text = this._favoriteListActive
				? ("已命名，" + this.BuildFavoriteListCursorText())
				: ("已命名 " + shown + " 为 " + name + "，共 " + this._favoriteStations.Count + " 个");
			this._accessibilityAnnouncer.Announce(text, false);
		}

		/// <summary>
		/// 按当前排序方式重排内存里的收藏。按频率走老的 SortFavoriteStations（加载、跳转同一套）；
		/// 按名字时用当前区域性比（中文按读音），没起名的排最后，同名再按频率定先后。
		/// 频率是唯一键，怎么排都不丢条目；写盘时按这个顺序写，下次启动加载仍会按频率重排。
		/// </summary>
		private void ApplyFavoriteSort()
		{
			if (this._favoriteSort == MainForm.FavoriteSort.Frequency)
			{
				this.SortFavoriteStations();
				return;
			}
			this._favoriteStations.Sort(delegate(MainForm.FavoriteStation left, MainForm.FavoriteStation right)
			{
				bool leftNamed = !string.IsNullOrEmpty(left.Name);
				bool rightNamed = !string.IsNullOrEmpty(right.Name);
				if (leftNamed != rightNamed)
				{
					return leftNamed ? -1 : 1;
				}
				if (leftNamed)
				{
					int byName = string.Compare(left.Name, right.Name, StringComparison.CurrentCulture);
					if (byName != 0)
					{
						return byName;
					}
				}
				return left.Frequency.CompareTo(right.Frequency);
			});
		}

		/// <summary>
		/// L：在按频率和按名字之间切换收藏列表的排序。只重排这张表，不动收藏内容；
		/// 光标跟着刚才指着的那一条走，免得切换之后「第 3 个」悄悄换成了别的台。
		/// </summary>
		private void ToggleFavoriteListSort()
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
			long keepFrequency = this._favoriteStations[this._favoriteListCursor].Frequency;
			this._favoriteSort = (this._favoriteSort == MainForm.FavoriteSort.Frequency) ? MainForm.FavoriteSort.Name : MainForm.FavoriteSort.Frequency;
			this.ApplyFavoriteSort();
			int index = this.FindFavoriteIndex(keepFrequency);
			this._favoriteListCursor = (index >= 0) ? index : 0;
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("FAVORITE LIST sort=" + ((this._favoriteSort == MainForm.FavoriteSort.Name) ? "name" : "frequency")
					+ " count=" + count + " cursor=" + (this._favoriteListCursor + 1));
			}
			string order = (this._favoriteSort == MainForm.FavoriteSort.Name) ? "已按名字排序" : "已按频率排序，从低到高";
			this._accessibilityAnnouncer.Announce(order + "，" + this.BuildFavoriteListCursorText(), false);
		}

		/// <summary>
		/// E：把当前全部收藏导出成一个文本文件，放在收藏电台文件夹里，文件名带时分秒。
		/// 格式与收藏电台.txt 相同（一行一条，井号开头的行是说明），可以按 I 直接导进来，
		/// 也可以改名成收藏电台.txt 整体替换。同一秒内连按不覆盖（MakeUniqueFilePath）。
		/// </summary>
		private void ExportFavoriteStationsForKeyboard()
		{
			int count = this._favoriteStations.Count;
			if (count == 0)
			{
				this._accessibilityAnnouncer.Announce("收藏列表是空的，没有可以导出的", false);
				return;
			}
			DateTime now = DateTime.Now;
			string folder = this.ResolveFavoriteFolder();
			string path = Path.Combine(folder, "收藏-导出-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt");
			path = MainForm.MakeUniqueFilePath(path);
			try
			{
				Directory.CreateDirectory(folder);
				// 无 BOM：与收藏电台.txt 同一种写法，记事本和本程序的导入都认。
				File.WriteAllText(path, this.BuildFavoriteStationsExportText(now), new UTF8Encoding(false));
			}
			catch (Exception ex)
			{
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("FAVORITE EXPORT fail path=" + path + " ex=" + ex.GetType().Name + " msg=" + ex.Message);
				}
				this._accessibilityAnnouncer.Announce("导出失败，写不进收藏电台文件夹", false);
				return;
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("FAVORITE EXPORT ok path=" + path + " count=" + count);
			}
			string where = this.OnceHint("favorite-export-path", "，在收藏电台文件夹里");
			this._accessibilityAnnouncer.Announce("已导出 " + count + " 条收藏" + where, false);
		}

		/// <summary>导出文件正文：三行井号说明，再每条一行，行格式与收藏文件逐字相同。</summary>
		private string BuildFavoriteStationsExportText(DateTime now)
		{
			StringBuilder builder = new StringBuilder();
			builder.Append("# SDR# 收藏电台导出\r\n");
			builder.Append("# 每行一个收藏，格式是 频率:解调模式:设置快照:台名。在收藏列表里按 I 可以直接导入，改名成收藏电台.txt 也能整体替换。\r\n");
			builder.Append("# 导出时间：").Append(now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
				.Append("，条数：").Append(this._favoriteStations.Count).Append("\r\n");
			for (int i = 0; i < this._favoriteStations.Count; i++)
			{
				builder.Append(MainForm.FormatFavoriteStationLine(this._favoriteStations[i])).Append("\r\n");
			}
			return builder.ToString();
		}

		/// <summary>
		/// I：从文本文件导入收藏。弹系统文件选择框选一个文本文件（本程序导出的、
		/// 别的电脑上的收藏电台.txt 都行）。频率是唯一键：已有的频率按导入件更新模式与设置
		/// （导入件没带模式的保持原样），导入件没写名字的保留原来的名字；没有的频率新增。
		/// 导入后按当前排序重排并写盘。读不出、认不出、选空都不改任何东西，只说明一句。
		/// </summary>
		private void ImportFavoriteStationsForKeyboard()
		{
			if (this._favoritesLoadFailed)
			{
				// 收藏文件那次没读出来，内存里的表是空的；这时合并进来再写盘，等于用导入件盖掉原收藏。
				this._accessibilityAnnouncer.Announce("收藏文件这次没读出来，先不导入，免得把原来的收藏盖掉", false);
				return;
			}
			string fileName;
			using (OpenFileDialog dialog = new OpenFileDialog())
			{
				dialog.Title = "选择要导入的收藏文件";
				dialog.Filter = "收藏文本 (*.txt)|*.txt|所有文件 (*.*)|*.*";
				string folder = this.ResolveFavoriteFolder();
				if (Directory.Exists(folder))
				{
					dialog.InitialDirectory = folder;
				}
				if (dialog.ShowDialog(this) != DialogResult.OK)
				{
					this._accessibilityAnnouncer.Announce("已取消导入", false);
					return;
				}
				fileName = dialog.FileName;
			}
			string text;
			try
			{
				using (FileStream stream = new FileStream(fileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
				using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
				{
					text = reader.ReadToEnd();
				}
			}
			catch (Exception ex)
			{
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("FAVORITE IMPORT read fail path=" + fileName + " ex=" + ex.GetType().Name + " msg=" + ex.Message);
				}
				this._accessibilityAnnouncer.Announce("读不出这个文件，收藏没有改动", false);
				return;
			}
			long keepFrequency = -1L;
			if (this._favoriteListActive && this._favoriteListCursor >= 0 && this._favoriteListCursor < this._favoriteStations.Count)
			{
				keepFrequency = this._favoriteStations[this._favoriteListCursor].Frequency;
			}
			string[] array = MainForm.SplitFavoriteEntries(text);
			int added = 0;
			int updated = 0;
			int skipped = 0;
			for (int i = 0; i < array.Length; i++)
			{
				MainForm.FavoriteStation incoming;
				if (!MainForm.TryParseFavoriteEntry(array[i], out incoming))
				{
					skipped++;
					continue;
				}
				int existingIndex = this.FindFavoriteIndex(incoming.Frequency);
				if (existingIndex >= 0)
				{
					MainForm.FavoriteStation merged = this._favoriteStations[existingIndex];
					if (incoming.HasMode)
					{
						merged.Mode = incoming.Mode;
						merged.HasMode = true;
						merged.State = incoming.State;
					}
					if (!string.IsNullOrEmpty(incoming.Name))
					{
						merged.Name = incoming.Name;
					}
					this._favoriteStations[existingIndex] = merged;
					updated++;
				}
				else
				{
					this._favoriteStations.Add(incoming);
					added++;
				}
			}
			if (added == 0 && updated == 0)
			{
				if (this._accessibilityAnnouncer.DiagEnabled)
				{
					this._accessibilityAnnouncer.Diag("FAVORITE IMPORT empty path=" + fileName + " skipped=" + skipped);
				}
				this._accessibilityAnnouncer.Announce("文件里没有能认出来的收藏，什么都没改", false);
				return;
			}
			this.ApplyFavoriteSort();
			this.SaveFavoriteStations();
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("FAVORITE IMPORT ok path=" + fileName + " added=" + added + " updated=" + updated
					+ " skipped=" + skipped + " count=" + this._favoriteStations.Count);
			}
			if (this._favoriteListActive)
			{
				int keepIndex = (keepFrequency > 0L) ? this.FindFavoriteIndex(keepFrequency) : -1;
				this._favoriteListCursor = (keepIndex >= 0) ? keepIndex : 0;
			}
			string summary = "已导入 " + (added + updated) + " 条，新增 " + added + " 条，更新 " + updated + " 条";
			if (skipped > 0)
			{
				summary += "，跳过 " + skipped + " 行认不出的";
			}
			summary += "，现在共 " + this._favoriteStations.Count + " 个";
			if (this._favoriteListActive && this._favoriteStations.Count > 0)
			{
				summary += "，" + this.BuildFavoriteListCursorText();
			}
			this._accessibilityAnnouncer.Announce(summary, false);
		}
	}

	/// <summary>
	/// 台名输入的模态对话框。与频率输入同款：单开窗口是因为主窗体的 SpectrumKeyFilter
	/// 只在主窗体自己持焦时才接管按键，窗口一弹出就自动放行，
	/// 字母不会被当成解调模式快捷键，中文输入法也照常可用。
	/// </summary>
	internal sealed class FavoriteNameDialog : Form
	{
		private readonly Label _hintLabel;
		private readonly TextBox _inputBox;
		private readonly Button _okButton;
		private readonly Button _cancelButton;
		private string _favoriteName;

		public string FavoriteName
		{
			get
			{
				return this._favoriteName;
			}
		}

		public FavoriteNameDialog(string frequencyText, string currentName)
		{
			this._favoriteName = null;
			this.Text = "台名与备注";
			this.FormBorderStyle = FormBorderStyle.FixedDialog;
			this.StartPosition = FormStartPosition.CenterParent;
			this.MaximizeBox = false;
			this.MinimizeBox = false;
			this.ShowInTaskbar = false;
			this.ClientSize = new Size(468, 158);

			string hint = "给 " + frequencyText + " 起名字或写备注。回车确认，Esc 取消；清空后确认等于删掉名字。";
			hint += "最多 40 个字，不能有英文的冒号和逗号，中文标点可以。";
			this._hintLabel = new Label();
			this._hintLabel.Text = hint;
			this._hintLabel.Location = new Point(14, 12);
			this._hintLabel.Size = new Size(440, 46);
			this._hintLabel.AccessibleName = "输入说明";
			this._hintLabel.TabStop = false;

			this._inputBox = new TextBox();
			this._inputBox.Location = new Point(14, 64);
			this._inputBox.Size = new Size(440, 24);
			this._inputBox.AccessibleName = "台名";
			this._inputBox.AccessibleDescription = "输入台名或备注，最多 40 个字。留空并确认等于删除名字。";
			this._inputBox.Text = (currentName == null) ? string.Empty : currentName;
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
			// 预填现有名字并全选：改名时读屏会先念一遍旧名，盲人改几个字即可。
			this._inputBox.Focus();
			this._inputBox.SelectAll();
		}

		private void HandleOkClick(object sender, EventArgs e)
		{
			string normalized;
			string error = MainForm.CheckFavoriteName(this._inputBox.Text, out normalized);
			if (error != null)
			{
				// 不关闭对话框：错误用系统消息框说，读屏对它的支持最确定。
				MessageBox.Show(this, error, "名字有误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
				this._inputBox.Focus();
				this._inputBox.SelectAll();
				return;
			}
			this._favoriteName = normalized;
			this.DialogResult = DialogResult.OK;
			this.Close();
		}
	}
}
