using SDRSharp.Radio;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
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
		internal static void WriteCrashReport(string source, Exception exception)
		{
			try
			{
				string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestLogs");
				Directory.CreateDirectory(folder);
				StringBuilder text = new StringBuilder();
				text.Append("==== ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append(" [").Append(source).AppendLine("] ====");
				text.AppendLine((exception == null) ? "(exception == null)" : exception.ToString());
				text.AppendLine();
				File.AppendAllText(Path.Combine(folder, "crash.txt"), text.ToString(), new UTF8Encoding(false));
			}
			catch (Exception)
			{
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
