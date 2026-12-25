using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SDRSharp
{
	public partial class MainForm
	{
		// 一键清空本地数据（M38）。
		//
		// 程序在部署目录里散着六个文件夹，除收藏外都是"只增不减"，用久了目录越来越大，
		// 而盲人看不到文件夹，也就判断不出哪个能删、删了会丢什么。
		// 所以这里做的不是"一个键删光"，而是：先把每类有多少念出来，再让人只清不要的那类，
		// 而且一律送回收站 —— 误删一次就够让人再也不敢用这个功能。
		//
		// 三步：Ctrl+Shift+9 念清单 → 按数字选类 → 再按同一个数字确认。
		// 确认用"再按同一个数字"而不是回车或 Ctrl：手已经在数字区，换键就多一次摸键；
		// 同一个键连按两下，误触概率也远低于"任意确认键"。

		/// <summary>清单里的六个可选类别。数字就是按键，与播报里的序号一一对应。</summary>
		private enum ClearDataCategory
		{
			None = 0,
			SignalList = 1,
			Snapshot = 2,
			ListenLog = 3,
			Diag = 4,
			Recording = 5,
			All = 6,
			Favorites = 9
		}

		/// <summary>菜单挂太久会一直偷吃数字键，所以也要超时，只是给得比确认宽。</summary>
		private const int CleanupMenuTimeoutMs = 30000;

		/// <summary>二次确认的有效期。过期就当没按过，避免"过一会儿又按同一个数字"直接删掉。</summary>
		private const int CleanupConfirmTimeoutMs = 10000;

		private const long CleanupOneMegabyte = 1048576L;

		// SHFileOperation 的 wFunc 与 fFlags。只送回收站，不做永久删除：
		// 永久删除没有退路，而这个功能本来就是破坏性的，后悔药值这几十行。
		private const uint CleanupFoDelete = 0x0003;
		private const ushort CleanupFofSilent = 0x0004;
		private const ushort CleanupFofNoConfirmation = 0x0010;
		private const ushort CleanupFofAllowUndo = 0x0040;
		private const ushort CleanupFofNoErrorUi = 0x0400;

		private bool _cleanupMenuArmed;
		private DateTime _cleanupMenuUntil;
		private DateTime _cleanupMenuSpokenAt = DateTime.MinValue;
		private MainForm.ClearDataCategory _cleanupPending;
		private DateTime _cleanupPendingUntil;
		private System.Windows.Forms.Timer _cleanupTimer;

		// 这里绝不能写 Pack = 1。C 的 SHFILEOPSTRUCTW 里 fFlags 是 WORD（2 字节），
		// 紧跟的 BOOL 要按 4 字节对齐，两者之间本来有 2 字节填充；写成 Pack = 1 会消掉
		// 这段填充，导致 fAnyOperationsAborted 及其后两个字段全部前移 2 字节。
		// 后果是 SHFileOperation 写回的"是否中止"被读到别的地方，于是每次删除都被判成
		// 已中止、统统记 failed；它按 C 布局去取 lpszProgressTitle 时还会落到缓冲区之外。
		// 默认布局在 32 位下与编译器一致，不要手写 Pack。
		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct SHFILEOPSTRUCT
		{
			public IntPtr hwnd;
			public uint wFunc;
			[MarshalAs(UnmanagedType.LPWStr)]
			public string pFrom;
			[MarshalAs(UnmanagedType.LPWStr)]
			public string pTo;
			public ushort fFlags;
			[MarshalAs(UnmanagedType.Bool)]
			public bool fAnyOperationsAborted;
			public IntPtr hNameMappings;
			[MarshalAs(UnmanagedType.LPWStr)]
			public string lpszProgressTitle;
		}

		// 项目里已有 DllImport 先例（A11yDevices 的 ole32、ZdsrSpeech 的 kernel32），
		// 这里加 shell32 不破坏任何约定，也不必为此引入 Microsoft.VisualBasic。
		[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
		private static extern int SHFileOperation(ref MainForm.SHFILEOPSTRUCT lpFileOp);

		/// <summary>
		/// 念清单。这一步不动任何状态之外的东西，也不删文件：它唯一的作用是让人听清
		/// "哪一类有多少"，再决定要不要往下走。
		/// </summary>
		private void StartDataCleanupMenu()
		{
			// 按住 9 不放时，系统每 33 毫秒补发一次 KEYDOWN，同一份清单会念十几遍。
			// 用时间窗挡，而不是"菜单已打开就不念"：后者会让"想再听一遍"失效，
			// 隔半秒重按才是人正常的重听动作。
			if ((DateTime.Now - this._cleanupMenuSpokenAt).TotalMilliseconds < 600.0)
			{
				return;
			}
			this._cleanupMenuSpokenAt = DateTime.Now;
			// 上一次的待确认状态一律作废：先按 1 又跑去按 9，不能把两次选择叠在一起。
			this._cleanupPending = MainForm.ClearDataCategory.None;
			this._cleanupMenuArmed = true;
			this._cleanupMenuUntil = DateTime.Now.AddMilliseconds((double)MainForm.CleanupMenuTimeoutMs);
			this.EnsureCleanupTimer();
			StringBuilder text = new StringBuilder();
			text.Append("清空数据。");
			text.Append("一，").Append(this.DescribeCleanupChoice(MainForm.ClearDataCategory.SignalList));
			text.Append("二，").Append(this.DescribeCleanupChoice(MainForm.ClearDataCategory.Snapshot));
			text.Append("三，").Append(this.DescribeCleanupChoice(MainForm.ClearDataCategory.ListenLog));
			text.Append("四，").Append(this.DescribeCleanupChoice(MainForm.ClearDataCategory.Diag));
			text.Append("五，").Append(this.DescribeCleanupChoice(MainForm.ClearDataCategory.Recording));
			// "全部"只含一至四。录音是用户主动按 Ctrl 加 R 留下的，收藏是不可再生的，
			// 这两类混进"全部"里，一次误按就找不回来了。
			text.Append("六，以上一至四全部。");
			text.Append("九，收藏电台，").Append(this._favoriteStations.Count).Append(" 条。");
			text.Append("按数字选择，Escape 取消。");
			this._accessibilityAnnouncer.Announce(text.ToString(), false);
		}

		/// <summary>
		/// 菜单与二次确认的按键入口。必须在分发器最前面调用：
		/// 一是要早于列表与读屏区（否则在列表里按数字会被它们吃掉），
		/// 二是要早于修饰键分组判定（否则菜单打开时按 Ctrl 加数字会直接掉到 return false，
		/// 菜单就关不掉了）。
		/// 调用方要带上修饰键：带修饰键的数字是"重开清单"，裸数字才是选择与确认。
		/// 长按补发的 KEYDOWN 不在这里挡：这里看不到按键是否重复，
		/// 由 StartDataCleanupMenu 的时间窗自行吸收。
		/// 返回 true 表示这个键已经消费掉，调用方不要再往下处理。
		/// </summary>
		private bool HandleCleanupMenuKey(Keys key, bool ctrl, bool shift)
		{
			// 先收拾过期状态。这里不播报：可能紧接着就要处理本次按键，
			// "已取消"和"已调到"两句话挤在一起只会让人以为按错了。
			this.ExpireCleanupState(false);

			bool menuOpen = this._cleanupMenuArmed || this._cleanupPending != MainForm.ClearDataCategory.None;
			if (!menuOpen)
			{
				return false;
			}

			if (key == Keys.Escape)
			{
				// 待确认时按 Escape 才需要强调"没有删除任何文件"，
				// 只是关清单的话，用户本来就知道什么都没删。
				bool pending = this._cleanupPending != MainForm.ClearDataCategory.None;
				this.CancelCleanupState();
				this._accessibilityAnnouncer.Announce(pending ? "已取消，没有删除任何文件" : "已取消", false);
				return true;
			}

			int digit = MainForm.CleanupDigitFromKey(key);
			if (digit >= 0 && (ctrl || shift))
			{
				// 带修饰键的数字仍然是"打开清单"：连按 Ctrl 加 Shift 加 9 是在"再听一遍"，
				// 不该被当成选中第九类，否则想重听清单的人会直接进到收藏的确认。
				this.StartDataCleanupMenu();
				return true;
			}
			if (digit >= 0)
			{
				MainForm.ClearDataCategory category;
				if (!MainForm.TryParseCleanupCategory(digit, out category))
				{
					// 七、八这种没定义的数字：状态不动，只提醒一句，别把菜单关了又得重念。
					this._accessibilityAnnouncer.Announce("没有这个选项。按一至六，或者九", false);
					return true;
				}
				this.ConfirmAndClear(category);
				return true;
			}

			// 数字与 Escape 之外的任何键：关掉菜单，把按键照常往下传。
			// 绝不吃掉用户的正常操作 —— 他可能只是想调频率，忘了菜单还开着。
			this.CancelCleanupState();
			return false;
		}

		/// <summary>
		/// 选类与确认。同一个类别按第二次才是真删；
		/// 改按别的类别只是换一个待确认目标，不会顺手把上一个删掉。
		/// </summary>
		private void ConfirmAndClear(MainForm.ClearDataCategory category)
		{
			bool menuOpen = this._cleanupMenuArmed || this._cleanupPending != MainForm.ClearDataCategory.None;
			if (category == MainForm.ClearDataCategory.None || !menuOpen)
			{
				return;
			}
			if (this._cleanupPending == category && DateTime.Now <= this._cleanupPendingUntil)
			{
				this._cleanupPending = MainForm.ClearDataCategory.None;
				this._cleanupMenuArmed = false;
				this.ExecuteCleanup(category);
				return;
			}
			// 正在录制时拒绝清录音：自动停录会把用户正在录的节目截断，
			// 而他按这个键的本意只是"清掉旧文件"。
			if (category == MainForm.ClearDataCategory.Recording && this._audioRecorder != null)
			{
				this.CancelCleanupState();
				this._accessibilityAnnouncer.Announce("正在录音，先按 Ctrl 加 R 停止录音，再来清空", false);
				return;
			}
			string[] files = this.ResolveCleanupFiles(category);
			if (files.Length == 0)
			{
				// 空着也要出声：静默会让人以为键没生效，接着再按，反而更乱。
				this.CancelCleanupState();
				this._accessibilityAnnouncer.Announce(this.CleanupCategoryName(category) + "里没有可删的文件", false);
				return;
			}
			this._cleanupPending = category;
			this._cleanupPendingUntil = DateTime.Now.AddMilliseconds((double)MainForm.CleanupConfirmTimeoutMs);
			this._cleanupMenuArmed = false;
			this.EnsureCleanupTimer();
			StringBuilder text = new StringBuilder();
			text.Append("即将清空").Append(this.CleanupCategoryName(category));
			text.Append("，").Append(this.DescribeCleanupAmount(category, files));
			text.Append("，会放进回收站。再按一次 ").Append(MainForm.CleanupDigitForCategory(category));
			text.Append(" 确认，按 Escape 取消");
			this._accessibilityAnnouncer.Announce(text.ToString(), false);
		}

		/// <summary>真正动手。这一层只做删除与播报，确认逻辑全在上一层。</summary>
		private void ExecuteCleanup(MainForm.ClearDataCategory category)
		{
			this.CancelCleanupState();
			// 收藏的"数量"是条数，不是文件数：这个类别永远只有一个文件，
			// 念"1 个文件"会让人以为只删了一条。必须在清空内存之前取。
			int favoriteCount = (category == MainForm.ClearDataCategory.Favorites)
				? this._favoriteStations.Count : 0;
			string[] files = this.ResolveCleanupFiles(category);
			long bytes = MainForm.SumCleanupBytes(files);
			bool touchesDiag = (category == MainForm.ClearDataCategory.Diag || category == MainForm.ClearDataCategory.All);
			// 写句柄是常开的，不停线程就删不掉主文件，或者删完又被写回一半。
			// ShutdownDiag 可以重复调用；线程退出时会自己关文件，所以删完能直接重启。
			if (touchesDiag)
			{
				this._accessibilityAnnouncer.ShutdownDiag();
			}
			int deleted = 0;
			int failed = 0;
			for (int i = 0; i < files.Length; i++)
			{
				if (MainForm.DeleteOneFileToRecycleBin(files[i]))
				{
					deleted++;
				}
				else
				{
					failed++;
				}
			}
			bool diagRestartFailed = false;
			if (touchesDiag)
			{
				// 不重启的话，本次会话后半程没有日志，而且不会有任何提示。
				// 旧线程没能停住时它拒绝起新线程（两个写手抢同一个文件），这里必须说出来。
				diagRestartFailed = !this._accessibilityAnnouncer.RestartDiagWriter();
			}
			// 收藏是唯一"不可再生"的一类：文件送进回收站之后还要清内存，
			// 否则退出时 SaveFavoriteStations 会用内存里的旧数据把文件重写回来，等于没删。
			// 但只在删成功时清：删不掉还清内存，退出时那一份又会被写回磁盘，
			// 里外对不上，比干脆不动更糟。
			if (category == MainForm.ClearDataCategory.Favorites && failed == 0)
			{
				if (this._favoriteListActive)
				{
					// 列表里的条目已经被删掉了，继续留着光标只会指向不存在的东西。
					this.ExitFavoriteList(false);
				}
				this._favoriteStations.Clear();
				// 这里故意不写盘：文件刚送进回收站，立刻又写回一个空文件，
				// 在资源管理器里看着就像没删掉。内存清空之后，下次有变化或退出时
				// 自然会按空列表重写，那份文件只是配置载体，不是数据残留。
			}
			// 录音列表若正开着，里面还挂着已删的文件名，重扫一次才是真实的。
			if (category == MainForm.ClearDataCategory.Recording && this._recordingListActive)
			{
				this.RefreshRecordingList();
			}
			if (this._accessibilityAnnouncer.DiagEnabled)
			{
				this._accessibilityAnnouncer.Diag("CLEAR kind=" + MainForm.CleanupDiagKind(category)
					+ " files=" + deleted + " bytes=" + bytes + " failed=" + failed
					+ " result=" + ((failed == 0) ? "ok" : ((deleted == 0) ? "fail" : "partial")));
			}
			StringBuilder text = new StringBuilder();
			if (deleted == 0 && failed == 0)
			{
				// 从"确认"到"执行"之间，文件可能已经被别的方式清掉了。
				// 这不是失败，如实说一句，别念成"0 个文件正被占用"。
				text.Append(this.CleanupCategoryName(category)).Append("里已经没有可删的文件了");
			}
			else if (deleted == 0)
			{
				text.Append("删不掉").Append(this.CleanupCategoryName(category));
				if (category == MainForm.ClearDataCategory.Favorites)
					text.Append("，文件可能正被占用");
				else
					text.Append("，").Append(failed).Append(" 个文件可能正被占用");
			}
			else
			{
				text.Append("已清空").Append(this.CleanupCategoryName(category));
				if (category == MainForm.ClearDataCategory.Favorites)
				{
					// 与确认句口径保持一致：确认时说"6 条"，结果也必须说"6 条"。
					text.Append("，").Append(favoriteCount).Append(" 条");
				}
				else
				{
					text.Append("，").Append(deleted).Append(" 个文件，");
					text.Append(MainForm.FormatCleanupSize(bytes));
				}
				text.Append("，已放进回收站");
				if (failed > 0)
				{
					text.Append("。另有 ").Append(failed).Append(" 个删不掉，可能正被占用");
				}
				else
				{
					// 送回收站不等于腾出空间，这句必须说，否则"清空了但硬盘没变"会让人以为功能坏了。
					text.Append("。要真正腾出空间，还得清空回收站");
				}
			}
			if (diagRestartFailed)
			{
				text.Append("。诊断日志写线程没能停下，本次会话后面的日志不会写盘");
			}
			this._accessibilityAnnouncer.Announce(text.ToString(), false);
		}

		/// <summary>清单里的一项：类别名 + 有几个 + 多大。</summary>
		private string DescribeCleanupChoice(MainForm.ClearDataCategory category)
		{
			string[] files = this.ResolveCleanupFiles(category);
			return this.CleanupCategoryName(category) + "，" + this.DescribeCleanupAmount(category, files) + "。";
		}

		/// <summary>
		/// "12 个文件，共 1.2 兆"。收藏特殊处理成条数：
		/// 它永远只有一个文件，念"1 个文件"完全看不出删掉的是八条还是三条。
		/// </summary>
		private string DescribeCleanupAmount(MainForm.ClearDataCategory category, string[] files)
		{
			if (files.Length == 0)
			{
				return "空目录";
			}
			if (category == MainForm.ClearDataCategory.Favorites)
			{
				return this._favoriteStations.Count.ToString(CultureInfo.InvariantCulture) + " 条";
			}
			long bytes = MainForm.SumCleanupBytes(files);
			return files.Length.ToString(CultureInfo.InvariantCulture) + " 个文件，共 " + MainForm.FormatCleanupSize(bytes);
		}

		/// <summary>类别的播报名。念得出来才算数，所以不用枚举名。</summary>
		private string CleanupCategoryName(MainForm.ClearDataCategory category)
		{
			switch (category)
			{
				case MainForm.ClearDataCategory.SignalList:
					return "信号列表";
				case MainForm.ClearDataCategory.Snapshot:
					return "设置快照";
				case MainForm.ClearDataCategory.ListenLog:
					return "收听日志";
				case MainForm.ClearDataCategory.Diag:
					return "诊断日志";
				case MainForm.ClearDataCategory.Recording:
					return "录音";
				case MainForm.ClearDataCategory.All:
					return "信号列表、设置快照、收听日志和诊断日志";
				case MainForm.ClearDataCategory.Favorites:
					return "收藏电台";
				default:
					return "数据";
			}
		}

		/// <summary>
		/// 逐类列出要删的文件。全部是"算出来的"而不是"记住的"：
		/// 用户可能手动往这些目录里塞过东西，按目录列才不会漏。
		/// </summary>
		private string[] ResolveCleanupFiles(MainForm.ClearDataCategory category)
		{
			List<string> files = new List<string>();
			switch (category)
			{
				case MainForm.ClearDataCategory.SignalList:
					this.AddCleanupFiles(files, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "信号列表"), "*.txt", null);
					break;
				case MainForm.ClearDataCategory.Snapshot:
					this.AddCleanupFiles(files, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "设置快照"), "*.txt", null);
					break;
				case MainForm.ClearDataCategory.ListenLog:
					this.AddCleanupFiles(files, this.ResolveListenLogFolder(), "*.txt", null);
					break;
				case MainForm.ClearDataCategory.Diag:
					this.AddCleanupDiagFiles(files);
					break;
				case MainForm.ClearDataCategory.Recording:
					// 录音目录可以在配置里改到别处，兜底目录也要一起清，
					// 否则换了目录之后旧录音永远没人清理。
					this.AddCleanupFiles(files, this.ResolveRecordingFolder(), "*.wav", "SDR-");
					this.AddCleanupFiles(files, this.ResolveRecordingFallbackFolder(), "*.wav", "SDR-");
					break;
				case MainForm.ClearDataCategory.Favorites:
					this.AddCleanupFile(files, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, MainForm.FavoriteFolderName, MainForm.FavoriteFileName));
					break;
				case MainForm.ClearDataCategory.All:
					this.AddCleanupFiles(files, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "信号列表"), "*.txt", null);
					this.AddCleanupFiles(files, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "设置快照"), "*.txt", null);
					this.AddCleanupFiles(files, this.ResolveListenLogFolder(), "*.txt", null);
					this.AddCleanupDiagFiles(files);
					break;
			}
			return files.ToArray();
		}

		/// <summary>诊断日志是"主文件 + 一份轮转备份"，两份都要清，留一半不算清空。</summary>
		private void AddCleanupDiagFiles(List<string> files)
		{
			string path = this._accessibilityAnnouncer.DiagFilePath;
			if (!string.IsNullOrEmpty(path))
			{
				this.AddCleanupFile(files, path);
				this.AddCleanupFile(files, path + ".1");
			}
			// 1.8.60：崩溃日志和它的轮转备份也归在「诊断日志」类里一起清，
			// 否则只能在资源管理器里手动去 TestLogs 目录删。
			string crashFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestLogs");
			this.AddCleanupFile(files, Path.Combine(crashFolder, "crash.txt"));
			this.AddCleanupFile(files, Path.Combine(crashFolder, "crash.old.txt"));
		}

		private void AddCleanupFile(List<string> files, string path)
		{
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				return;
			}
			// 录音目录与兜底目录可能是同一个，收藏与"全部"也可能重叠，按路径去重。
			for (int i = 0; i < files.Count; i++)
			{
				if (string.Equals(files[i], path, StringComparison.OrdinalIgnoreCase))
				{
					return;
				}
			}
			files.Add(path);
		}

		/// <summary>
		/// 按通配符收一批文件。filePrefix 是「这个目录里哪些文件确实是程序写的」：
		/// 录音目录可以由配置项指到别处（比如整个盘的音乐目录），没有前缀就等于
		/// 「用户指哪就删光哪」，所以录音只认 SDR- 开头的 wav。
		/// </summary>
		private void AddCleanupFiles(List<string> files, string folder, string pattern, string filePrefix)
		{
			if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
			{
				return;
			}
			// 没有文件名前缀的目录只认程序目录底下的那几个；越界的整个跳过，
			// 不做「先删了再说」——回收站能恢复，但没人会想到去恢复。
			if (string.IsNullOrEmpty(filePrefix))
			{
				string full;
				try
				{
					full = Path.GetFullPath(folder);
				}
				catch (Exception)
				{
					return;
				}
				if (!full.StartsWith(AppDomain.CurrentDomain.BaseDirectory, StringComparison.OrdinalIgnoreCase))
				{
					return;
				}
			}
			string[] found;
			try
			{
				found = Directory.GetFiles(folder, pattern, SearchOption.TopDirectoryOnly);
			}
			catch (Exception)
			{
				return;
			}
			for (int i = 0; i < found.Length; i++)
			{
				if (!string.IsNullOrEmpty(filePrefix)
					&& !Path.GetFileName(found[i]).StartsWith(filePrefix, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				this.AddCleanupFile(files, found[i]);
			}
		}

		/// <summary>
		/// 一个文件送回收站。SHFileOperation 的双 null 结尾要靠 pFrom 自己带一个，
		/// 因为封送 LPWStr 只会补一个 null。
		/// </summary>
		private static bool DeleteOneFileToRecycleBin(string path)
		{
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				return false;
			}
			try
			{
				MainForm.SHFILEOPSTRUCT op = new MainForm.SHFILEOPSTRUCT();
				op.wFunc = MainForm.CleanupFoDelete;
				op.pFrom = path + "\0";
				op.fFlags = (ushort)(MainForm.CleanupFofAllowUndo | MainForm.CleanupFofNoConfirmation
					| MainForm.CleanupFofSilent | MainForm.CleanupFofNoErrorUi);
				int rc = MainForm.SHFileOperation(ref op);
				return rc == 0 && !op.fAnyOperationsAborted;
			}
			catch (Exception)
			{
				return false;
			}
		}

		private static long SumCleanupBytes(string[] files)
		{
			long total = 0L;
			for (int i = 0; i < files.Length; i++)
			{
				try
				{
					FileInfo info = new FileInfo(files[i]);
					if (info.Exists)
					{
						total += info.Length;
					}
				}
				catch (Exception)
				{
				}
			}
			return total;
		}

		/// <summary>
		/// 容量念成"1点2 兆"。整数兆不念小数位：一点零兆听着像没删干净。
		/// 不足一兆一律念"不足一兆"——十三万字节没人能换算。
		/// </summary>
		private static string FormatCleanupSize(long bytes)
		{
			if (bytes <= 0L)
			{
				return "零";
			}
			if (bytes < MainForm.CleanupOneMegabyte)
			{
				return "不足一兆";
			}
			double megabytes = (double)bytes / (double)MainForm.CleanupOneMegabyte;
			double rounded = Math.Round(megabytes);
			if (Math.Abs(megabytes - rounded) < 0.05)
			{
				return ((long)rounded).ToString(CultureInfo.InvariantCulture) + " 兆";
			}
			return megabytes.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', '点') + " 兆";
		}

		private void EnsureCleanupTimer()
		{
			if (this._cleanupTimer == null)
			{
				this._cleanupTimer = new Timer();
				this._cleanupTimer.Interval = 500;
				this._cleanupTimer.Tick += this.CleanupTimerTick;
			}
			this._cleanupTimer.Start();
		}

		/// <summary>
		/// 超时靠定时器判，而不是"等下一次按键"：确认态挂着不管的话，
		/// 过十分钟再按同一个数字就直接删了，那正是超时要防的事。
		/// </summary>
		private void CleanupTimerTick(object sender, EventArgs e)
		{
			if (this.ExpireCleanupState(true) && this._cleanupTimer != null)
			{
				this._cleanupTimer.Stop();
			}
		}

		/// <summary>收拾过期状态。返回 true 表示现在两个状态都空了。</summary>
		private bool ExpireCleanupState(bool announce)
		{
			DateTime now = DateTime.Now;
			if (this._cleanupPending != MainForm.ClearDataCategory.None && now > this._cleanupPendingUntil)
			{
				this._cleanupPending = MainForm.ClearDataCategory.None;
				if (announce)
				{
					this._accessibilityAnnouncer.Announce("已取消，没有删除任何文件", false);
				}
			}
			if (this._cleanupMenuArmed && now > this._cleanupMenuUntil)
			{
				this._cleanupMenuArmed = false;
				if (announce && this._cleanupPending == MainForm.ClearDataCategory.None)
				{
					this._accessibilityAnnouncer.Announce("清空菜单已关闭，没有删除任何文件", false);
				}
			}
			return this._cleanupPending == MainForm.ClearDataCategory.None && !this._cleanupMenuArmed;
		}

		private void CancelCleanupState()
		{
			this._cleanupMenuArmed = false;
			this._cleanupPending = MainForm.ClearDataCategory.None;
			if (this._cleanupTimer != null)
			{
				this._cleanupTimer.Stop();
			}
		}

		/// <summary>数字键与小键盘数字都算，主键盘区按累了可以换手。</summary>
		private static int CleanupDigitFromKey(Keys key)
		{
			// 枚举值之间没有减法运算符，必须先转成 int 再减。
			int value = (int)key;
			if (key >= Keys.D0 && key <= Keys.D9)
			{
				return value - (int)Keys.D0;
			}
			if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
			{
				return value - (int)Keys.NumPad0;
			}
			return -1;
		}

		private static bool TryParseCleanupCategory(int digit, out MainForm.ClearDataCategory category)
		{
			switch (digit)
			{
				case 1:
					category = MainForm.ClearDataCategory.SignalList;
					return true;
				case 2:
					category = MainForm.ClearDataCategory.Snapshot;
					return true;
				case 3:
					category = MainForm.ClearDataCategory.ListenLog;
					return true;
				case 4:
					category = MainForm.ClearDataCategory.Diag;
					return true;
				case 5:
					category = MainForm.ClearDataCategory.Recording;
					return true;
				case 6:
					category = MainForm.ClearDataCategory.All;
					return true;
				case 9:
					category = MainForm.ClearDataCategory.Favorites;
					return true;
				default:
					category = MainForm.ClearDataCategory.None;
					return false;
			}
		}

		private static int CleanupDigitForCategory(MainForm.ClearDataCategory category)
		{
			return (int)category;
		}

		/// <summary>日志里的类别名用英文短词：诊断日志要能一眼 grep，不该混中文。</summary>
		private static string CleanupDiagKind(MainForm.ClearDataCategory category)
		{
			switch (category)
			{
				case MainForm.ClearDataCategory.SignalList:
					return "list";
				case MainForm.ClearDataCategory.Snapshot:
					return "snapshot";
				case MainForm.ClearDataCategory.ListenLog:
					return "listenlog";
				case MainForm.ClearDataCategory.Diag:
					return "diag";
				case MainForm.ClearDataCategory.Recording:
					return "recording";
				case MainForm.ClearDataCategory.All:
					return "all";
				case MainForm.ClearDataCategory.Favorites:
					return "favorites";
				default:
					return "none";
			}
		}
	}
}
