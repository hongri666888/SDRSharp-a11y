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
			Exception ex = (Exception)e.ExceptionObject;
			StackTrace stackTrace = new StackTrace(ex);
			StringBuilder stringBuilder = new StringBuilder();
			StackFrame[] frames = stackTrace.GetFrames();
			foreach (StackFrame stackFrame in frames)
			{
				stringBuilder.AppendLine("at " + stackFrame.GetMethod().Module.Name + "." + stackFrame.GetMethod().ReflectedType.Name + "." + stackFrame.GetMethod().Name + "  (IL offset: 0x" + stackFrame.GetILOffset().ToString("x") + ")");
			}
			// 固定写到程序目录的 TestLogs：从快捷方式启动时工作目录不一定是程序目录，
			// 用相对路径会把 crash.txt 落在别处，事后找不到。
			try
			{
				string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestLogs");
				Directory.CreateDirectory(folder);
				File.WriteAllText(Path.Combine(folder, "crash.txt"), ex.Message + Environment.NewLine + stringBuilder);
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
