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

		/// <summary>收到消息后等一会儿再枚举：一次插拔常连发好几条，合并成一次，顺带躲开设备还没就绪的空窗。</summary>
		private const int DeviceCheckDelayMs = 600;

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
		/// 构造函数里只读一个配置，不枚举：枚举留到第一拍定时器，
		/// 那时播报器已经就绪，日志能落地，也不占启动时间。
		/// </summary>
		private void InstallDeviceWatcher()
		{
			// 默认开：全部代价只是"插拔时枚举一次"，不插拔就一分钱不花，不会越用越慢。
			this._deviceWatcherEnabled = Utils.GetBooleanSetting("A11y.AnnounceDeviceChanges", true);
		}

		/// <summary>由 MainForm.WndProc 调用：只登记"有变动"，枚举留到 600 毫秒后做一次。</summary>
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
			bool currentOutputLost = false;
			if (this.CollectDeviceChanges(this._deviceRenderSnapshot, render, "音频输出设备", clauses, true))
			{
				currentOutputLost = true;
			}
			this.CollectDeviceChanges(this._deviceCaptureSnapshot, capture, "音频输入设备", clauses, false);
			this._deviceRenderSnapshot = render;
			this._deviceCaptureSnapshot = capture;

			if (clauses.Count == 0)
			{
				// 插的是 U 盘、鼠标之类，与声音无关；只留一行日志，不打扰用户。
				this.DeviceLog("DEVICE nodes changed, no audio endpoint change");
				return;
			}
			if (currentOutputLost)
			{
				clauses.Add("当前输出设备已失效，请在输出设备列表中选择其他设备，再停止后重新开始");
			}
			string text = string.Join("；", clauses.ToArray());
			this.DeviceLog("DEVICE change: " + text);
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Announce(text, false);
			}
		}

		/// <summary>比对一组设备的前后差异，把句子塞进 clauses；返回"当前输出设备是否被移除"。</summary>
		private bool CollectDeviceChanges(Dictionary<string, string> before, Dictionary<string, string> after,
			string label, List<string> clauses, bool isOutput)
		{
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
					}
				}
			}
			foreach (KeyValuePair<string, string> newPair in after)
			{
				if (!before.ContainsKey(newPair.Key))
				{
					arrived.Add(newPair.Value);
				}
			}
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

		private void DeviceLog(string message)
		{
			if (this._accessibilityAnnouncer != null)
			{
				this._accessibilityAnnouncer.Diag(message);
			}
		}
	}
}
