using SDRSharp.Radio;
using SDRSharp.Radio.PortAudio;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SDRSharp
{
	/// <summary>
	/// Windows Core Audio 的只读端点枚举。
	/// 为什么不用 SDR# 自带的 PortAudio 枚举：那份设备表是 PortAudio 初始化时建好的快照，
	/// 插拔之后不保证刷新（WASAPI 要显式要求刷新才不会读到旧表），拿它判断"有没有新设备"会得出错误结论。
	/// Core Audio 的 EnumAudioEndpoints 每次调用都反映当前真实状态。
	/// 这里只读、不改任何设备、不注册回调，用完立刻释放。
	/// </summary>
	internal static class A11yAudioEndpoints
	{
		private const int DataFlowRender = 0;
		private const int DataFlowCapture = 1;
		private const int DeviceStateActive = 1;
		private const int StgmRead = 0;
		private const int VtLpWStr = 31;

		/// <summary>PKEY_Device_FriendlyName：就是 Windows 声音设置里显示的那个名字。</summary>
		private static readonly PropertyKey FriendlyNameKey = new PropertyKey
		{
			FormatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
			PropertyId = 14
		};

		/// <summary>
		/// 读当前所有"活跃"音频端点，返回 端点ID -> 友好名称。
		/// 用端点 ID 做键而不是名字：同一个名字可能同时挂在两套主机 API 上，名字会撞，ID 不会。
		/// 枚举失败返回 null，让调用方保留旧快照，避免把"读不到"误判成"全被拔了"。
		/// </summary>
		internal static Dictionary<string, string> Read(bool capture)
		{
			Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			IMMDeviceEnumerator enumerator = null;
			IMMDeviceCollection collection = null;
			try
			{
				enumerator = (IMMDeviceEnumerator)new MmDeviceEnumerator();
				int hr = enumerator.EnumAudioEndpoints(capture ? DataFlowCapture : DataFlowRender, DeviceStateActive, out collection);
				if (hr != 0 || collection == null)
				{
					return null;
				}
				int count;
				if (collection.GetCount(out count) != 0)
				{
					return null;
				}
				for (int i = 0; i < count; i++)
				{
					IMMDevice device = null;
					try
					{
						if (collection.Item(i, out device) != 0 || device == null)
						{
							continue;
						}
						string id = ReadId(device);
						if (string.IsNullOrEmpty(id))
						{
							continue;
						}
						string name = ReadFriendlyName(device);
						result[id] = string.IsNullOrEmpty(name) ? "未命名设备" : name.Trim();
					}
					catch (Exception)
					{
						// 单个端点读不出来不影响其他端点，跳过即可。
					}
					finally
					{
						ReleaseCom(device);
					}
				}
				return result;
			}
			catch (Exception)
			{
				return null;
			}
			finally
			{
				ReleaseCom(collection);
				ReleaseCom(enumerator);
			}
		}

		private static string ReadId(IMMDevice device)
		{
			IntPtr pointer;
			if (device.GetId(out pointer) != 0 || pointer == IntPtr.Zero)
			{
				return null;
			}
			try
			{
				return Marshal.PtrToStringUni(pointer);
			}
			finally
			{
				// 这个字符串是 CoTaskMemAlloc 出来的，必须自己还回去，否则每次枚举都漏一点。
				Marshal.FreeCoTaskMem(pointer);
			}
		}

		private static string ReadFriendlyName(IMMDevice device)
		{
			IPropertyStore store = null;
			try
			{
				if (device.OpenPropertyStore(StgmRead, out store) != 0 || store == null)
				{
					return null;
				}
				PropertyKey key = FriendlyNameKey;
				PropVariant variant;
				if (store.GetValue(ref key, out variant) != 0)
				{
					return null;
				}
				try
				{
					if (variant.Vt != VtLpWStr || variant.Pointer == IntPtr.Zero)
					{
						return null;
					}
					return Marshal.PtrToStringUni(variant.Pointer);
				}
				finally
				{
					PropVariantClear(ref variant);
				}
			}
			catch (Exception)
			{
				return null;
			}
			finally
			{
				ReleaseCom(store);
			}
		}

		private static void ReleaseCom(object comObject)
		{
			if (comObject == null)
			{
				return;
			}
			try
			{
				Marshal.ReleaseComObject(comObject);
			}
			catch (Exception)
			{
			}
		}

		[DllImport("ole32.dll")]
		private static extern int PropVariantClear(ref PropVariant variant);

		[StructLayout(LayoutKind.Sequential)]
		private struct PropertyKey
		{
			public Guid FormatId;
			public int PropertyId;
		}

		/// <summary>
		/// PROPVARIANT 在 x64 上是 24 字节（联合体里有 16 字节的 DECIMAL），x86 上是 16 字节。
		/// 少声明一个 IntPtr 会让原生端写越界，把栈写坏，所以尾部必须留够。
		/// </summary>
		[StructLayout(LayoutKind.Sequential)]
		private struct PropVariant
		{
			public ushort Vt;
			public ushort Reserved1;
			public ushort Reserved2;
			public ushort Reserved3;
			public IntPtr Pointer;
			public IntPtr Tail;
		}

		[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
		private class MmDeviceEnumerator
		{
		}

		[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface IMMDeviceEnumerator
		{
			int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
		}

		[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface IMMDeviceCollection
		{
			int GetCount(out int count);

			int Item(int index, out IMMDevice device);
		}

		[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface IMMDevice
		{
			int Activate(ref Guid iid, int classContext, IntPtr activationParams, out IntPtr instance);

			int OpenPropertyStore(int access, out IPropertyStore properties);

			int GetId(out IntPtr id);

			int GetState(out int state);
		}

		[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
		private interface IPropertyStore
		{
			int GetCount(out int count);

			int GetAt(int index, out PropertyKey key);

			int GetValue(ref PropertyKey key, out PropVariant value);
		}
	}

	public partial class MainForm
	{
		/// <summary>WM_DEVICECHANGE：设备树有变动时系统广播给所有顶层窗口，不需要注册，也不会漏掉 USB 插拔。</summary>
		private const int WmDeviceChange = 0x0219;

		/// <summary>设备树变动。插拔、启用、禁用都会来这一条，是我们唯一能免费拿到的通用信号。</summary>
		private const int DbtDevNodesChanged = 0x0007;
		private const int DbtDeviceArrival = 0x8000;
		private const int DbtDeviceRemoveComplete = 0x8004;
		private const int DbtConfigChanged = 0x0018;

		/// <summary>
		/// 收到消息后等一会儿再枚举：一次插拔常连发好几条，合并成一次，顺带躲开设备还没就绪的空窗。
		/// 取 350 而不是 600：去抖窗口越长，"拔掉又插回"越容易被并成一次"什么都没变"的检查，
		/// 用户那一下拔插就白做了。慢设备在窗口里还没注册完的情况由补查兜住。
		/// </summary>
		private const int DeviceCheckDelayMs = 350;

		/// <summary>
		/// 有变化之后补查一次：USB 声卡从"插上"到"端点激活"有时差，
		/// 第一次枚举可能只看到半边。补查没有变化就自然结束，不会循环。
		/// </summary>
		private const int DeviceConfirmDelayMs = 1200;

		/// <summary>盯接收机（RTL-SDR 这类 USB 接收棒）的插拔：拔掉说一声，插回自动恢复接收。</summary>
		private const int ReceiverProbeIntervalMs = 1000;

		/// <summary>拔出后最多盯这么久：再久就不等了，用户自己决定怎么办。</summary>
		private const int ReceiverProbeWindowMs = 180000;

		/// <summary>插回后自动重启接收最多试几次。</summary>
		private const int ReceiverRestoreMaxAttempts = 3;

		private bool _receiverProbeActive;
		private int _receiverProbeDueTick;
		private int _receiverProbeDeadlineTick;
		private bool _receiverDetached;
		private bool _receiverProbeUnavailable;
		private int _receiverRestoreAttempts;

		/// <summary>判定"接收停了"是不是刚插拔过设备引起的，窗口取 5 秒。</summary>
		private const int DeviceChangeWindowMs = 5000;

		private bool _deviceWatcherEnabled;
		private bool _deviceBaselineReady;
		private bool _deviceCheckPending;
		private int _deviceCheckDueTick;
		private int _deviceLastChangeTick;
		private Dictionary<string, string> _deviceRenderSnapshot;
		private Dictionary<string, string> _deviceCaptureSnapshot;

		/// <summary>
		/// 刚被拔掉的那个输出设备名。设备插回同名端点时据此自动重连：
		/// 插进来别的设备不该动音频，只有"还回来的那一个"才值得去接。
		/// </summary>
		private string _audioOutputLostName;

		/// <summary>本次插拔里发现失效的设备回来了。先播报，再动手重连。</summary>
		private string _audioReconnectTarget;

		/// <summary>重连进行中。StopRadio 会忙等 FFT 线程，防重入比追求并发重要。</summary>
		private bool _audioReconnecting;

		/// <summary>自动重连开关。关掉后只播报不动作，留给用户自己按快捷键。</summary>
		private bool _autoReconnectAudio;

		/// <summary>设备表刷新开关。真机上若某个驱动对重入 PortAudio 敏感，可以关掉，退化成只播报。</summary>
		private bool _autoRefreshAudioDevices;

		/// <summary>插拔发生在正在接收时：设备表不能动，记下来，等用户停止接收再补。</summary>
		private bool _deviceTableRefreshPending;

		/// <summary>重入 PortAudio 失败过。失败后再试只会把下一次停止也拖下水，直接停手。</summary>
		private bool _deviceTableRefreshBroken;

		/// <summary>刷新次数，只用于日志对齐。</summary>
		private int _deviceRefreshCount;

		/// <summary>
		/// 构造函数里只读一个配置，不枚举：枚举留到第一拍定时器，
		/// 那时播报器已经就绪，日志能落地，也不占启动时间。
		/// </summary>
		private void InstallDeviceWatcher()
		{
			// 默认开：全部代价只是"插拔时枚举一次"，不插拔就一分钱不花，不会越用越慢。
			this._deviceWatcherEnabled = Utils.GetBooleanSetting("A11y.AnnounceDeviceChanges", true);
			this._autoReconnectAudio = Utils.GetBooleanSetting("A11y.AutoReconnectAudio", true);
			this._autoRefreshAudioDevices = Utils.GetBooleanSetting("A11y.RefreshAudioDevices", true);
		}

		/// <summary>由 MainForm.WndProc 调用：只登记"有变动"，枚举留到几百毫秒后做一次（见 DeviceCheckDelayMs）。</summary>
		private void HandleDeviceChangeMessage(ref Message m)
		{
			if (!this._deviceWatcherEnabled || m.Msg != WmDeviceChange)
			{
				return;
			}
			// 低 16 位才是事件码：DBT_DEVICEARRIVAL 的高位另有含义，不能整字比较。
			int reason = m.WParam.ToInt32() & 0xFFFF;
			if (reason != DbtDevNodesChanged && reason != DbtDeviceArrival
				&& reason != DbtDeviceRemoveComplete && reason != DbtConfigChanged)
			{
				return;
			}
			this._deviceLastChangeTick = Environment.TickCount;
			this._deviceCheckPending = true;
			this._deviceCheckDueTick = Environment.TickCount + DeviceCheckDelayMs;
			// 接收棒不是音频端点，上面那套枚举永远看不到它；
			// 这里另外盯一个可信信号：rtlsdr 自己的设备计数。
			this.ArmReceiverProbe();
		}

		/// <summary>
		/// 由既有 20 毫秒定时器驱动，不新增定时器：
		/// 没有待办时只做两次布尔判断，不枚举、不分配、不加锁。
		/// </summary>
		private void DevicesTick()
		{
			if (!this._deviceWatcherEnabled)
			{
				return;
			}
			// 接收棒探针每拍都要跑，不能挂在下面那些"有待办才动"的分支后面。
			this.ReceiverProbeTick();
			if (!this._deviceBaselineReady)
			{
				this._deviceBaselineReady = true;
				this.DeviceRefreshSnapshot(true);
				return;
			}
			if (!this._deviceCheckPending)
			{
				return;
			}
			if (unchecked(Environment.TickCount - this._deviceCheckDueTick) < 0)
			{
				return;
			}
			this._deviceCheckPending = false;
			this.DeviceRefreshSnapshot(false);
		}

		/// <summary>取一份端点快照；不是基线就顺带比对并播报变化。</summary>
		private void DeviceRefreshSnapshot(bool baseline)
		{
			Dictionary<string, string> render = A11yAudioEndpoints.Read(false);
			Dictionary<string, string> capture = A11yAudioEndpoints.Read(true);
			if (render == null && capture == null)
			{
				// Core Audio 这一侧都读不到：这台机器上没有这套接口，关掉，别每次插拔都白试一遍。
				this._deviceWatcherEnabled = false;
				this.DeviceLog("DEVICE endpoints unavailable, watcher off");
				return;
			}
			if (render == null)
			{
				render = this._deviceRenderSnapshot;
			}
			if (capture == null)
			{
				capture = this._deviceCaptureSnapshot;
			}

			if (baseline)
			{
				this._deviceRenderSnapshot = render;
				this._deviceCaptureSnapshot = capture;
				this.DeviceLog("DEVICE watch on render=" + MainForm.DeviceCountOf(render)
					+ " capture=" + MainForm.DeviceCountOf(capture));
				return;
			}

			if (this._deviceRenderSnapshot == null && this._deviceCaptureSnapshot == null)
			{
				this._deviceRenderSnapshot = render;
				this._deviceCaptureSnapshot = capture;
				return;
			}

			List<string> clauses = new List<string>();
			int arrivedOutput;
			int arrivedInput;
			bool currentOutputLost = this.CollectDeviceChanges(this._deviceRenderSnapshot, render, "音频输出设备", clauses, true, out arrivedOutput);
			this.CollectDeviceChanges(this._deviceCaptureSnapshot, capture, "音频输入设备", clauses, false, out arrivedInput);
			this._deviceRenderSnapshot = render;
			this._deviceCaptureSnapshot = capture;

			if (clauses.Count == 0)
			{
				// 插的是 U 盘、鼠标之类，与声音无关；只留一行日志，不打扰用户。
				this.DeviceLog("DEVICE nodes changed, no audio endpoint change");
				return;
			}
			// 设备表本身也要跟着换：PortAudio 只在初始化时抄一份设备表，
			// 不重新初始化，插进来的设备永远不会出现在下拉框里，用户根本选不到。
			bool refreshed = false;
			string switchedOutput = null;
			if (this._autoRefreshAudioDevices)
			{
				if (this.IsAudioIdle())
				{
					string outputBefore = this.SelectedDeviceName(this.outputDeviceComboBox);
					refreshed = this.RefreshAudioDeviceTables(false);
					string outputAfter = this.SelectedDeviceName(this.outputDeviceComboBox);
					if (refreshed && !string.IsNullOrEmpty(outputBefore) && !string.IsNullOrEmpty(outputAfter)
						&& !MainForm.DeviceNameMatches(outputBefore, outputAfter))
					{
						switchedOutput = outputAfter;
					}
				}
				else
				{
					// 正在接收时不能重入 PortAudio：此时关流会连着音频一起断。
					this._deviceTableRefreshPending = true;
					if ((arrivedOutput + arrivedInput) > 0)
					{
						clauses.Add("新设备在停止接收后加入设备列表");
					}
				}
			}
			if (currentOutputLost)
			{
				// 停着的时候刚才已经换表并自动选了默认设备：
				// 这时再说"请选择其他设备"就和事实对不上了。
				clauses.Add(switchedOutput != null
					? "当前输出设备已失效，已自动切换到" + switchedOutput + "，停止后重新开始即可"
					: "当前输出设备已失效，请在输出设备列表中选择其他设备，再停止后重新开始");
			}
			else if (switchedOutput != null)
			{
				clauses.Add("输出设备已改为" + switchedOutput);
			}
			// 失效的那个设备回来了：把"正在重连"并进同一句，用户不用为同一件事听两遍。
			string reconnectTarget = null;
			if (this._autoReconnectAudio && !this._audioReconnecting
				&& !string.IsNullOrEmpty(this._audioReconnectTarget))
			{
				reconnectTarget = this._audioReconnectTarget;
				clauses.Add("正在重新连接音频输出");
			}
			this._audioReconnectTarget = null;
			string text = string.Join("；", clauses.ToArray());
			this.DeviceLog("DEVICE change: " + text);
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Announce(text, false);
			}
			// 补查一次：端点激活有时比事件晚，第一次枚举可能只看到半边。
			this._deviceCheckPending = true;
			this._deviceCheckDueTick = Environment.TickCount + DeviceConfirmDelayMs;
			if (reconnectTarget != null)
			{
				this._audioOutputLostName = null;
				this.ReconnectAudioOutput(reconnectTarget);
			}
		}

		/// <summary>比对一组设备的前后差异，把句子塞进 clauses；返回"当前输出设备是否被移除"。</summary>
		private bool CollectDeviceChanges(Dictionary<string, string> before, Dictionary<string, string> after,
			string label, List<string> clauses, bool isOutput, out int arrivedCount)
		{
			arrivedCount = 0;
			if (before == null || after == null)
			{
				return false;
			}
			bool currentOutputLost = false;
			List<string> gone = new List<string>();
			List<string> arrived = new List<string>();
			foreach (KeyValuePair<string, string> oldPair in before)
			{
				if (!after.ContainsKey(oldPair.Key))
				{
					gone.Add(oldPair.Value);
					if (isOutput && this.DeviceNameIsCurrentOutput(oldPair.Value))
					{
						currentOutputLost = true;
						this._audioOutputLostName = oldPair.Value;
					}
				}
			}
			foreach (KeyValuePair<string, string> newPair in after)
			{
				if (!before.ContainsKey(newPair.Key))
				{
					arrived.Add(newPair.Value);
					if (isOutput && !string.IsNullOrEmpty(this._audioOutputLostName)
						&& MainForm.DeviceNameMatches(newPair.Value, this._audioOutputLostName))
					{
						this._audioReconnectTarget = newPair.Value;
					}
				}
			}
			arrivedCount = arrived.Count;
			if (gone.Count > 0)
			{
				clauses.Add("已移除" + label + "，" + string.Join("、", gone.ToArray()));
			}
			if (arrived.Count > 0)
			{
				clauses.Add("已接入" + label + "，" + string.Join("、", arrived.ToArray()));
			}
			return currentOutputLost;
		}

		/// <summary>
		/// 被移除的是不是当前正在用的那个输出设备。
		/// PortAudio 在 WASAPI 与 MME 下拿到的名字长短不一（MME 截到 31 个字符），
		/// 所以除了完全相等，再按"互相包含"兜一层，宁可多判也不要漏判。
		/// </summary>
		private bool DeviceNameIsCurrentOutput(string name)
		{
			if (name == null || this.outputDeviceComboBox == null)
			{
				return false;
			}
			AudioDevice device = this.outputDeviceComboBox.SelectedItem as AudioDevice;
			if (device == null || string.IsNullOrEmpty(device.Name))
			{
				return false;
			}
			string current = device.Name.Trim();
			string removed = name.Trim();
			if (current.Length == 0 || removed.Length == 0)
			{
				return false;
			}
			return string.Compare(current, removed, StringComparison.OrdinalIgnoreCase) == 0
				|| current.IndexOf(removed, StringComparison.OrdinalIgnoreCase) >= 0
				|| removed.IndexOf(current, StringComparison.OrdinalIgnoreCase) >= 0;
		}

		/// <summary>两个名字是否指同一个设备：完全相等或互相包含都算，与上面同一套宽松口径。</summary>
		private static bool DeviceNameMatches(string left, string right)
		{
			if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right))
			{
				return false;
			}
			string a = left.Trim();
			string b = right.Trim();
			if (a.Length == 0 || b.Length == 0)
			{
				return false;
			}
			return string.Compare(a, b, StringComparison.OrdinalIgnoreCase) == 0
				|| a.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0
				|| b.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0;
		}

		/// <summary>
		/// 失效的输出设备插回来后，把它重新选上并重启接收。
		/// 进来之前已经播过"正在重新连接"，这里只补结果，不再复述过程。
		/// 三级降级：新枚举里按名字找 -> 旧下拉框里按名字找 -> 默认设备，全失败才报错。
		/// 为什么要有第二级：PortAudio 的设备表是初始化时建的快照，插拔后
		/// Pa_GetDeviceCount 未必反映新状态；而旧对象的端口索引在插座不变时往往仍然有效。
		/// </summary>
		private void ReconnectAudioOutput(string targetName)
		{
			this._audioReconnecting = true;
			bool wasPlaying = this._streamControl != null && this._streamControl.IsPlaying;
			try
			{
				this.DeviceLog("DEVICE reconnect try name=" + targetName + " playing=" + (wasPlaying ? "1" : "0"));
				if (wasPlaying)
				{
					// 先停再换表：设备表只在没有流的时候能重入，
					// 顺带把"旧表里按索引猜"的降级路换成真的新表。
					this._deviceTableRefreshPending = false;
					this.StopRadio();
					this.RefreshAudioDeviceTables(false);
				}
				AudioDevice chosen = this.ResolveOutputDeviceForReconnect(targetName);
				if (chosen == null)
				{
					this.DeviceLog("DEVICE reconnect fail reason=no-device");
					this.SpeakDeviceReconnect(wasPlaying
						? "音频输出重连失败，现在没有任何输出设备，接收已停止"
						: "音频输出重连失败，没有可用设备");
					return;
				}
				// 已经停着就不必重启：把设备选好，等用户自己按 Ctrl 加 Shift 加空格。
				if (wasPlaying)
				{
					this.StartRadio();
					if (this._streamControl == null || !this._streamControl.IsPlaying)
					{
						this.DeviceLog("DEVICE reconnect fail reason=start-failed name=" + chosen.Name);
						this.SpeakDeviceReconnect("音频输出重连失败，" + chosen.Name + " 打不开，请按 Ctrl 加 Shift 加空格 停止后手动选择设备");
						return;
					}
				}
				this.DeviceLog("DEVICE reconnect ok name=" + chosen.Name + " index=" + chosen.Index
					+ " restarted=" + (wasPlaying ? "1" : "0"));
				this.SpeakDeviceReconnect(wasPlaying
					? "已重新连接音频输出，" + chosen.Name
					: "音频输出已切回，" + chosen.Name);
			}
			catch (Exception ex)
			{
				this.DeviceLog("DEVICE reconnect fail reason=" + ex.GetType().Name);
				this.SpeakDeviceReconnect("音频输出重连失败，" + ex.Message + "，请按 Ctrl 加 Shift 加空格 停止后手动选择设备");
			}
			finally
			{
				this._audioReconnecting = false;
			}
		}

		/// <summary>三级降级地找出该用哪个输出设备。</summary>
		private AudioDevice ResolveOutputDeviceForReconnect(string targetName)
		{
			List<AudioDevice> fresh = null;
			try
			{
				fresh = AudioDevice.GetDevices(DeviceDirection.Output);
			}
			catch (Exception)
			{
				fresh = null;
			}
			AudioDevice matched = MainForm.FindDeviceByName(fresh, targetName);
			if (matched != null)
			{
				this.RebuildOutputDeviceList(fresh, matched);
				this.DeviceLog("DEVICE reconnect note=fresh-table-hit index=" + matched.Index);
				return matched;
			}
			AudioDevice old = this.FindDeviceInCurrentList(targetName);
			if (old != null)
			{
				this.DeviceLog("DEVICE reconnect note=stale-table, reuse old index=" + old.Index);
				this.outputDeviceComboBox.SelectedItem = old;
				return old;
			}
			AudioDevice fallback = MainForm.FindDefaultDevice(fresh);
			if (fallback != null)
			{
				this.DeviceLog("DEVICE reconnect note=fallback-to-default name=" + fallback.Name);
				this.RebuildOutputDeviceList(fresh, fallback);
				return fallback;
			}
			return null;
		}

		/// <summary>在当前下拉框里按名字找已有项。</summary>
		private AudioDevice FindDeviceInCurrentList(string name)
		{
			if (this.outputDeviceComboBox == null)
			{
				return null;
			}
			foreach (object item in this.outputDeviceComboBox.Items)
			{
				AudioDevice device = item as AudioDevice;
				if (device != null && MainForm.DeviceNameMatches(device.Name, name))
				{
					return device;
				}
			}
			return null;
		}

		/// <summary>
		/// 用新枚举结果重建下拉框并选中 selected。
		/// 只在"新表里确实找到了目标"时调用：找不到就重建，会把还能用的旧对象从列表里抹掉。
		/// </summary>
		private void RebuildOutputDeviceList(List<AudioDevice> devices, AudioDevice selected)
		{
			if (devices == null || devices.Count == 0 || this.outputDeviceComboBox == null)
			{
				return;
			}
			this.outputDeviceComboBox.BeginUpdate();
			try
			{
				this.outputDeviceComboBox.Items.Clear();
				for (int i = 0; i < devices.Count; i++)
				{
					this.outputDeviceComboBox.Items.Add(devices[i]);
				}
			}
			finally
			{
				this.outputDeviceComboBox.EndUpdate();
			}
			this.outputDeviceComboBox.SelectedItem = selected;
		}

		private static AudioDevice FindDeviceByName(List<AudioDevice> devices, string name)
		{
			if (devices == null || string.IsNullOrEmpty(name))
			{
				return null;
			}
			for (int i = 0; i < devices.Count; i++)
			{
				if (MainForm.DeviceNameMatches(devices[i].Name, name))
				{
					return devices[i];
				}
			}
			return null;
		}

		private static AudioDevice FindDefaultDevice(List<AudioDevice> devices)
		{
			if (devices == null)
			{
				return null;
			}
			for (int i = 0; i < devices.Count; i++)
			{
				if (devices[i].IsDefault)
				{
					return devices[i];
				}
			}
			return null;
		}

		/// <summary>重连结果的播报。用排队通道：这不是用户刚按的键，不该打断他正在听的内容。</summary>
		private void SpeakDeviceReconnect(string text)
		{
			this.DeviceLog(text);
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Announce(text, false);
			}
		}

		/// <summary>
		/// 只有「声卡 IQ 输入」这一个源用得到音频输入设备；RTL-SDR 这类 USB 前端和 IQ 文件重放
		/// 都用不到。用不到时把下拉和它的标签一起藏掉，免得盲人 Tab 过去听到一串麦克风、
		/// 立体声混音之类与收音无关的设备，也免得误选之后把解码链搞乱。
		/// 切回声卡源时原样恢复，不改任何已保存的选择。
		/// </summary>
		private void UpdateAudioInputVisibility()
		{
			if (this.inputDeviceComboBox == null || this.iqSourceComboBox == null)
			{
				return;
			}
			string source = this.iqSourceComboBox.SelectedItem as string;
			bool needed = source != null && source.IndexOf("声卡", StringComparison.Ordinal) >= 0;
			if (this.inputDeviceComboBox.Visible == needed)
			{
				return;
			}
			this.inputDeviceComboBox.Visible = needed;
			if (this.label11 != null)
			{
				this.label11.Visible = needed;
			}
			if (this._accessibilityAnnouncer != null && !this._initializing)
			{
				this._accessibilityAnnouncer.Announce(needed
					? "当前信号源要用音频输入，已显示输入设备列表"
					: "当前信号源不用音频输入，已隐藏输入设备列表", false);
			}
		}

		/// <summary>当前是否没有任何音频流在跑：设备表只能在此时重入。</summary>
		private bool IsAudioIdle()
		{
			return this._streamControl == null || !this._streamControl.IsPlaying;
		}

		private string SelectedDeviceName(ComboBox box)
		{
			if (box == null)
			{
				return null;
			}
			AudioDevice device = box.SelectedItem as AudioDevice;
			return (device == null) ? null : device.Name;
		}

		/// <summary>
		/// 把 PortAudio 的设备表整个换新，再按名字把两个下拉框重新填一遍。
		/// 为什么必须重入：MME/DirectSound 的设备表是 Pa_Initialize 时抄下来的，
		/// 之后 Pa_GetDeviceCount 一直读那份旧表，插拔出来的设备永远不出现。
		/// 为什么只能在停止接收后做：Terminate 要求没有打开的流，播放中做会直接断音甚至崩。
		/// </summary>
		private bool RefreshAudioDeviceTables(bool announce)
		{
			if (this._deviceTableRefreshBroken || !this._autoRefreshAudioDevices)
			{
				return false;
			}
			if (!this.IsAudioIdle())
			{
				this._deviceTableRefreshPending = true;
				return false;
			}
			int terminate = -1;
			try
			{
				terminate = MainForm.PaTerminate();
			}
			catch (Exception ex)
			{
				this.DeviceLog("DEVICE table terminate exception=" + ex.GetType().Name);
			}
			// -10000 = paNotInitialized：本来就没初始化，直接往下走反而正好。
			if (terminate != 0 && terminate != PaNotInitialized)
			{
				// 没能终止就别再初始化：两次初始化会把 PortAudio 弄成半开状态。
				this.DeviceLog("DEVICE table terminate fail code=" + terminate);
				this._deviceTableRefreshBroken = true;
				return false;
			}
			int initialize = MainForm.PaInitialize();
			if (initialize != 0)
			{
				initialize = MainForm.PaInitialize();
			}
			if (initialize != 0)
			{
				this.DeviceLog("DEVICE table init fail code=" + initialize);
				this._deviceTableRefreshBroken = true;
				this.SpeakDeviceReconnect("音频设备列表刷新失败，请重启程序后再插拔设备");
				return false;
			}
			string oldOutput = this.SelectedDeviceName(this.outputDeviceComboBox);
			string oldInput = this.SelectedDeviceName(this.inputDeviceComboBox);
			bool outputOk = this.RefillDeviceComboBox(this.outputDeviceComboBox, DeviceDirection.Output, oldOutput);
			bool inputOk = this.RefillDeviceComboBox(this.inputDeviceComboBox, DeviceDirection.Input, oldInput);
			this._deviceRefreshCount++;
			string newOutput = this.SelectedDeviceName(this.outputDeviceComboBox);
			this.DeviceLog("DEVICE table refresh #" + this._deviceRefreshCount
				+ " output=" + (outputOk ? "ok" : "fail") + " input=" + (inputOk ? "ok" : "fail")
				+ " selected=" + (newOutput == null ? "?" : newOutput));
			if (announce && this.outputDeviceComboBox != null && this.inputDeviceComboBox != null)
			{
				string message = "设备列表已更新，输出设备" + this.outputDeviceComboBox.Items.Count
					+ "个，输入设备" + this.inputDeviceComboBox.Items.Count + "个";
				if (!string.IsNullOrEmpty(newOutput))
				{
					message += "，当前输出" + newOutput;
				}
				this.SpeakDeviceReconnect(message);
			}
			return outputOk || inputOk;
		}

		/// <summary>用新表重填一个下拉框，尽量把用户原来选的那个留住。</summary>
		private bool RefillDeviceComboBox(ComboBox box, DeviceDirection direction, string preferredName)
		{
			if (box == null)
			{
				return false;
			}
			List<AudioDevice> devices;
			try
			{
				devices = AudioDevice.GetDevices(direction);
			}
			catch (Exception ex)
			{
				this.DeviceLog("DEVICE table enumerate exception=" + ex.GetType().Name);
				return false;
			}
			if (devices == null || devices.Count == 0)
			{
				// 一个都枚举不到多半是驱动正在重启：保留旧列表，比清空成没有设备强。
				return false;
			}
			AudioDevice selected = MainForm.FindDeviceByName(devices, preferredName);
			if (selected == null)
			{
				selected = MainForm.FindDefaultDevice(devices);
			}
			if (selected == null)
			{
				selected = devices[0];
			}
			box.BeginUpdate();
			try
			{
				box.Items.Clear();
				for (int i = 0; i < devices.Count; i++)
				{
					box.Items.Add(devices[i]);
				}
			}
			finally
			{
				box.EndUpdate();
			}
			box.SelectedItem = selected;
			return true;
		}

		/// <summary>
		/// 停止接收后把欠下的设备表刷新补上，并告诉用户列表里现在有什么。
		/// 由 StopRadio 在流真正关掉之后调用一次。
		/// </summary>
		private void FlushPendingDeviceRefresh()
		{
			if (!this._deviceTableRefreshPending)
			{
				return;
			}
			this._deviceTableRefreshPending = false;
			this.RefreshAudioDeviceTables(true);
		}

		/// <summary>
		/// 当前信号源是不是 RTL-SDR：只有它能用 rtlsdr 的设备计数直接查在不在。
		/// 其他前端（Airspy、SpyServer、网络收音机）没有通用探针，不装上去猜。
		/// </summary>
		private bool ReceiverProbeSupported()
		{
			if (this._receiverProbeUnavailable || this.iqSourceComboBox == null)
			{
				return false;
			}
			string name = this.iqSourceComboBox.SelectedItem as string;
			return !string.IsNullOrEmpty(name)
				&& name.IndexOf("RTL-SDR", StringComparison.OrdinalIgnoreCase) >= 0;
		}

		/// <summary>设备树一有动静就布防；已经在盯就不重复布。</summary>
		private void ArmReceiverProbe()
		{
			if (!this.ReceiverProbeSupported())
			{
				return;
			}
			int now = Environment.TickCount;
			if (!this._receiverProbeActive)
			{
				this.DeviceLog("DEVICE receiver probe arm source=" + (this.iqSourceComboBox.SelectedItem as string));
			}
			this._receiverProbeActive = true;
			this._receiverProbeDueTick = now + ReceiverProbeIntervalMs;
			// 每次布防都要刷新窗口。原先只在「没拔出」时刷，拔出之后 deadline 停在
			// 断开那一刻的 180 秒之后；用户过了 180 秒再插回，设备变动消息照样进来，
			// 带着的却是一个过期 deadline，下一拍立刻判超时收工，「已重新接入」永远不播。
			this._receiverProbeDeadlineTick = now + ReceiverProbeWindowMs;
		}

		private void ReceiverProbeTick()
		{
			if (!this._receiverProbeActive)
			{
				return;
			}
			int now = Environment.TickCount;
			if (unchecked(now - this._receiverProbeDueTick) < 0)
			{
				return;
			}
			if (unchecked(now - this._receiverProbeDeadlineTick) > 0)
			{
				// 窗口到了：不再每秒枚一遍 USB，用户真要用时会自己按开始。
				this._receiverProbeActive = false;
				this.DeviceLog("DEVICE receiver probe timeout detached=" + (this._receiverDetached ? "1" : "0"));
				return;
			}
			this._receiverProbeDueTick = now + ReceiverProbeIntervalMs;
			int count = MainForm.ReadRtlDeviceCount();
			if (count < 0)
			{
				// 没有 rtlsdr.dll 或调用失败：记一次就停，别每秒都去撞一遍。
				this._receiverProbeUnavailable = true;
				this._receiverProbeActive = false;
				this.DeviceLog("DEVICE receiver probe unavailable");
				return;
			}
			if (count == 0 && !this._receiverDetached)
			{
				this.ReceiverHandleDetached();
				return;
			}
			if (count > 0 && this._receiverDetached)
			{
				this.ReceiverHandleRestored();
				return;
			}
			// 接收棒还在：这次变动跟它无关（鼠标、U 盘之类），
			// 立即收工，别拖着每秒枚一次 USB 到窗口结束。
			this._receiverProbeActive = false;
			this.DeviceLog("DEVICE receiver present count=" + count + " probe idle");
		}

		/// <summary>接收棒没了。不动流、不抢用户的操作，只告诉他发生了什么、接下来会怎样。</summary>
		private void ReceiverHandleDetached()
		{
			this._receiverDetached = true;
			this._receiverRestoreAttempts = 0;
			this._receiverProbeDeadlineTick = Environment.TickCount + ReceiverProbeWindowMs;
			bool playing = !this.IsAudioIdle();
			this.DeviceLog("DEVICE receiver detached playing=" + (playing ? "1" : "0"));
			this.SpeakDeviceReconnect(playing
				? "接收机已断开，信号会中断，插回后会自动恢复"
				: "接收机已断开，插回后即可继续使用");
		}

		/// <summary>接收棒回来了。原本在接收就自动停+开一次，把前端重新打开。</summary>
		private void ReceiverHandleRestored()
		{
			bool playing = !this.IsAudioIdle();
			this.DeviceLog("DEVICE receiver restored playing=" + (playing ? "1" : "0")
				+ " attempt=" + (this._receiverRestoreAttempts + 1));
			if (!playing)
			{
				this._receiverDetached = false;
				this._receiverProbeActive = false;
				this.SpeakDeviceReconnect("接收机已重新接入，按 Ctrl 加 Shift 加空格 开始接收");
				return;
			}
			this._receiverRestoreAttempts++;
			if (this._receiverRestoreAttempts > ReceiverRestoreMaxAttempts)
			{
				this._receiverDetached = false;
				this._receiverProbeActive = false;
				this.SpeakDeviceReconnect("接收机已接入，但自动恢复没成功，请按 Ctrl 加 Shift 加空格 停止后重新开始");
				return;
			}
			if (this._receiverRestoreAttempts == 1)
			{
				this.SpeakDeviceReconnect("接收机已重新接入，正在恢复接收");
			}
			try
			{
				this.StopRadio();
				this.StartRadio();
			}
			catch (Exception ex)
			{
				this.DeviceLog("DEVICE receiver restore exception=" + ex.GetType().Name);
			}
			bool restored = this._streamControl != null && this._streamControl.IsPlaying;
			this.DeviceLog("DEVICE receiver restore result playing=" + (restored ? "1" : "0")
				+ " attempt=" + this._receiverRestoreAttempts);
			if (restored)
			{
				this._receiverDetached = false;
				this._receiverProbeActive = false;
				this.SpeakDeviceReconnect("接收已恢复");
			}
		}

		/// <summary>
		/// 问 rtlsdr 自己"现在有几个设备"。拔掉就是 0，不依赖任何上层状态。
		/// 读不到（没安装/调用失败）返回 -1，让调用方停手而不是误判成"拔了"。
		/// </summary>
		private static int ReadRtlDeviceCount()
		{
			try
			{
				int count = MainForm.RtlDeviceCount();
				return (count < 0) ? -1 : count;
			}
			catch (Exception)
			{
				return -1;
			}
		}

		/// <summary>刚插拔过设备吗？用来把"接收已停"说得更具体，而不是笼统一句"没有数据"。</summary>
		private bool DeviceChangeHappenedAgo(int windowMs)
		{
			if (!this._deviceWatcherEnabled || this._deviceLastChangeTick == 0)
			{
				return false;
			}
			return unchecked(Environment.TickCount - this._deviceLastChangeTick) <= windowMs;
		}

		private static int DeviceCountOf(Dictionary<string, string> map)
		{
			return (map == null) ? 0 : map.Count;
		}

		/// <summary>PaError.paNotInitialized：Pa_Terminate 在"本来就没初始化"时返回它，不算失败。</summary>
		private const int PaNotInitialized = -10000;

		// PortAudio 的初始化/反初始化。SDRSharp.Radio 里那份是 internal，
		// 这里自己声明一份：DllImport 按模块名绑定，两处指的是同一个 PortAudio.dll，共享同一份状态。
		[DllImport("portaudio", CallingConvention = CallingConvention.Cdecl, EntryPoint = "Pa_Initialize")]
		private static extern int PaInitialize();

		[DllImport("portaudio", CallingConvention = CallingConvention.Cdecl, EntryPoint = "Pa_Terminate")]
		private static extern int PaTerminate();

		// RTL-SDR 的设备计数。插拔后这个数会真变，不像音频端点那样可能被驱动混淆。
		[DllImport("rtlsdr", CallingConvention = CallingConvention.Cdecl, EntryPoint = "rtlsdr_get_device_count")]
		private static extern int RtlDeviceCount();

		private void DeviceLog(string message)
		{
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Diag(message);
			}
		}
	}
}
