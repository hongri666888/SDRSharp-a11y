using System;
using System.Windows.Forms;

namespace SDRSharp.FrequencyEdit
{
	/// <summary>
	/// 频率控件的播报出口。由宿主（主界面项目）注入实现。
	/// 频率编辑项目不感知读屏软件、不读取配置、不依赖争渡接口，
	/// 只负责把"要念什么"告诉宿主。
	/// </summary>
	public interface IFrequencyAnnouncer
	{
		/// <summary>
		/// 按当前配置的格式生成频率的可读文本。
		/// </summary>
		string FormatFrequency(long frequency);

		/// <summary>
		/// 播报一段文本。debounce 为 true 时表示这是连续变化产生的播报，
		/// 实现方可以合并、延迟或丢弃中间值。
		/// </summary>
		void Announce(string text, bool debounce);

		/// <summary>
		/// 强制延迟播报：无视防抖窗口，在 delayMs 毫秒后播出。
		/// delayMs 小于等于 0 时等价于即时播报。
		/// 用途：避开读屏软件对方向键的即时处理（实测会在播报开始约 250ms 处掐断语音）。
		/// </summary>
		void AnnounceDelayed(string text, int delayMs);
	}

	/// <summary>
	/// 标准无障碍事件出口。Control.AccessibilityNotifyClients 是 protected，
	/// 只有 Control 派生类内部可以调用；AccessibleObject.NotifyClients 在本框架
	/// 版本中也不是 public。因此把这一能力抽象成接口，由控件自身实现，
	/// 宿主项目即可在不违反访问级别的前提下触发标准无障碍事件。
	/// 实现方必须是 Control 的派生类。
	/// </summary>
	public interface IAccessibleEventSource
	{
		/// <summary>
		/// 触发一次标准无障碍事件，语义等价于 Control.AccessibilityNotifyClients。
		/// </summary>
		void NotifyAccessibilityEvent(AccessibleEvents accEvent, int childId);

		/// <summary>
		/// 进入"短播报"状态：把可访问名称临时替换为 text，并清空值（Value）与说明（Description）。
		/// 用途：事件型后备通道下，读屏软件收到焦点事件会念"名称 + 角色 + 值 + 说明"，
		/// 若不收敛，每次切位都会念一大段。进入该状态后只剩"名称 + 角色"。
		/// </summary>
		void BeginShortAnnouncement(string text);

		/// <summary>
		/// 退出"短播报"状态：恢复说明，并把名称还原为"频率 + 当前值"的常规形式。
		/// </summary>
		void EndShortAnnouncement();
	}
}
