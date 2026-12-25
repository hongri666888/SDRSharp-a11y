using SDRSharp.Radio;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SDRSharp
{
	public static class Program
	{
		// 单实例互斥体：进程存活期间一直持有，进程结束时由系统回收。
		// 必须拦：SDR# 一旦被双开，第二个实例会抢 RTL 设备、打不开诊断日志，
		// 退出时还会覆盖前一个实例刚存下的波段参数——表现正好是"设置又丢了"。
		internal static Mutex _singleInstanceMutex;

		[STAThread]
		private static void Main()
		{
			// 已有实例在跑就不再起第二个：把它叫到前台，本次启动直接退出。
			if (!Program.TryEnterSingleInstance())
			{
				return;
			}
			AppDomain.CurrentDomain.UnhandledException += Program.CurrentDomain_UnhandledException;
			// 1.8.60：没 await 的任务里漏出来的异常也要落日志，不让它升级成进程级崩溃。
			TaskScheduler.UnobservedTaskException += Program.TaskScheduler_UnobservedTaskException;
			if (Environment.OSVersion.Platform == PlatformID.Win32Windows || Environment.OSVersion.Platform == PlatformID.Win32NT)
			{
				Process currentProcess = Process.GetCurrentProcess();
				currentProcess.PriorityBoostEnabled = true;
				currentProcess.PriorityClass = (ProcessPriorityClass)Utils.GetIntSetting("processPriority", 256);
				Utils.TimeBeginPeriod(1u);
			}
			DSPThreadPool.Initialize();
			Control.CheckForIllegalCrossThreadCalls = false;
			Application.EnableVisualStyles();
			// 界面线程上的未处理异常自己接住：
			// 默认会弹 WinForms 的「应用程序中发生了未经处理的异常…继续/退出」模态框，
			// 读屏用户看不见也按不对，一点「退出」整个会话就没了，事后还查不到堆栈。
			// 这里先落日志（TestLogs\crash.txt 带完整堆栈），再念一句，程序继续跑。
			Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
			Application.ThreadException += Program.Application_ThreadException;
			Application.Run(new MainForm());
			if (Environment.OSVersion.Platform == PlatformID.Win32Windows || Environment.OSVersion.Platform == PlatformID.Win32NT)
			{
				Utils.TimeEndPeriod(1u);
			}
			DSPThreadPool.Terminate();
			Application.Exit();
		}

		private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
		{
			Program.WriteCrashReport("后台线程", e.ExceptionObject as Exception);
		}

		/// <summary>
		/// 没被 await 的任务里漏出来的异常（1.8.60 起）：同样落崩溃日志，并标记已观察，
		/// 不让它升级成进程级未处理异常。只记一次，不弹窗。
		/// </summary>
		private static void TaskScheduler_UnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
		{
			Program.WriteCrashReport("后台任务", e.Exception);
			e.SetObserved();
		}

		/// <summary>
		/// 界面线程未处理异常（1.8.59 起）：记日志 + 念一句，不弹模态框、不退出进程。
		/// 只接得住界面线程；后台线程仍走 CurrentDomain_UnhandledException。
		/// </summary>
		private static void Application_ThreadException(object sender, ThreadExceptionEventArgs e)
		{
			Program.WriteCrashReport("界面线程", e.Exception);
			try
			{
				ZdsrSpeech.Speak("程序内部出了一次错，已经写进崩溃日志，继续运行", true);
			}
			catch (Exception)
			{
			}
		}

		/// <summary>
		/// 把异常完整写进程序目录的 TestLogs\crash.txt：时间、来源、异常全名、消息、堆栈、内部异常。
		/// 追加写，不覆盖上一次——连着崩两次时，第一次的记录才是现场。
		/// 用程序目录而不是相对路径：从快捷方式启动时工作目录不一定是程序目录。
		/// </summary>
		// 崩溃日志单个文件上限（1.8.60）：超了就把旧的改名成 crash.old.txt，只留一份旧的，
		// 免得异常反复触发时 crash.txt 越写越大、把磁盘慢慢吃满。
		private const long CrashReportMaxBytes = 262144L;

		internal static void WriteCrashReport(string source, Exception exception)
		{
			try
			{
				string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestLogs");
				Directory.CreateDirectory(folder);
				string crashPath = Path.Combine(folder, "crash.txt");
				try
				{
					if (File.Exists(crashPath) && new FileInfo(crashPath).Length >= Program.CrashReportMaxBytes)
					{
						string oldPath = Path.Combine(folder, "crash.old.txt");
						if (File.Exists(oldPath))
						{
							File.Delete(oldPath);
						}
						File.Move(crashPath, oldPath);
					}
				}
				catch (Exception)
				{
				}
				StringBuilder text = new StringBuilder();
				text.Append("==== ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append(" [").Append(source).AppendLine("] ====");
				text.AppendLine((exception == null) ? "(exception == null)" : exception.ToString());
				text.AppendLine();
				File.AppendAllText(crashPath, text.ToString(), new UTF8Encoding(false));
			}
			catch (Exception)
			{
			}
		}

		/// <summary>
		/// 启动时问一次「上次运行有没有留下没念过的崩溃记录」（1.8.60）。
		/// 有就返回一句短提示并记下已提示的文件长度（TestLogs\crash.seen）；
		/// 没有、或者这份已经提示过、或者日志被清过，返回 null。
		/// 只读不删，崩溃日志照旧留给排查。
		/// </summary>
		internal static string ConsumeCrashNotice()
		{
			try
			{
				string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestLogs");
				string crashPath = Path.Combine(folder, "crash.txt");
				string seenPath = Path.Combine(folder, "crash.seen");
				long current = File.Exists(crashPath) ? new FileInfo(crashPath).Length : 0L;
				long seen = 0L;
				try
				{
					if (File.Exists(seenPath))
					{
						long.TryParse(File.ReadAllText(seenPath, Encoding.UTF8).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out seen);
					}
				}
				catch (Exception)
				{
					seen = 0L;
				}
				if (current <= 0L)
				{
					if (seen != 0L)
					{
						try
						{
							File.WriteAllText(seenPath, "0", new UTF8Encoding(false));
						}
						catch (Exception)
						{
						}
					}
					return null;
				}
				if (current <= seen)
				{
					return null;
				}
				try
				{
					File.WriteAllText(seenPath, current.ToString(CultureInfo.InvariantCulture), new UTF8Encoding(false));
				}
				catch (Exception)
				{
				}
				return "上次运行出过一次错，已经记进崩溃日志";
			}
			catch (Exception)
			{
				return null;
			}
		}

		/// <summary>
		/// 抢单实例互斥体。已有实例在跑就尝试把它的窗口叫到前台并返回 false；
		/// 互斥体本身建不出来时返回 true——宁可多开一次，也不能让程序起不来。
		/// </summary>
		private static bool TryEnterSingleInstance()
		{
			try
			{
				bool createdNew;
				Program._singleInstanceMutex = new Mutex(true, "Local\\SDRSharp_A11y_SingleInstance", out createdNew);
				if (createdNew)
				{
					return true;
				}
				if (!Program.ActivateRunningInstance())
				{
					MessageBox.Show("SDR# 已经在运行。请切回已经打开的那个窗口，本次启动已取消。",
						"SDR#", MessageBoxButtons.OK, MessageBoxIcon.Information);
				}
				return false;
			}
			catch (Exception)
			{
				return true;
			}
		}

		/// <summary>
		/// 找出另一个同名进程的主窗口，还原并置前。窗口还没建好时返回 false。
		/// </summary>
		private static bool ActivateRunningInstance()
		{
			try
			{
				int self = Process.GetCurrentProcess().Id;
				foreach (Process process in Process.GetProcessesByName("SDRSharp"))
				{
					if (process.Id == self)
					{
						continue;
					}
					IntPtr handle = process.MainWindowHandle;
					if (handle == IntPtr.Zero)
					{
						continue;
					}
					Program.ShowWindow(handle, Program.SW_RESTORE);
					Program.SetForegroundWindow(handle);
					return true;
				}
			}
			catch (Exception)
			{
			}
			return false;
		}

		private const int SW_RESTORE = 9;

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

		[DllImport("user32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool SetForegroundWindow(IntPtr hWnd);
	}
}
