using System;
using System.Configuration;
using System.Windows.Forms;

namespace SDRSharp
{
	/// <summary>
	/// 可访问滑块（主程序 10 个滑块用）。
	///
	/// 现状：只把角色固定为 Slider，可访问值就是 TrackBar 原生刻度，读屏念"名称 滑块 数字"，
	/// 例如"音量 滑块 50"。这是人工明确要求的格式：不带单位、不做换算、不跟量程说明。
	///
	/// 换算能力（SetValueFormat）保留备用：将来若某个参数需要念物理量，
	/// 在 MainForm.ConfigureSliderSpeech 里注入一个 Func<int,string> 即可，不必换控件类型。
	/// 不碰 Minimum / Maximum / Value / 事件，滑块行为与保存的配置值完全不变。
	///
	/// 开关：A11y.TrackBarUnits，默认 true。设为 false 时强制走纯数字，不需要重新编译。
	/// </summary>
	internal sealed class A11yTrackBar : TrackBar
	{
		private static readonly bool UnitsEnabled = A11yTrackBar.ReadSwitch("A11y.TrackBarUnits", true);

		private Func<int, string> _valueFormat;

		/// <summary>注入刻度到朗读文本的换算。必须能接受量程内任意整数，不得抛出。</summary>
		public void SetValueFormat(Func<int, string> valueFormat)
		{
			this._valueFormat = valueFormat;
		}

		internal string FormatValue(int rawValue)
		{
			if (!A11yTrackBar.UnitsEnabled || this._valueFormat == null)
			{
				return rawValue.ToString();
			}
			try
			{
				return this._valueFormat(rawValue);
			}
			catch
			{
				// 换算失败只是朗读文本退化，绝不把异常抛进 WinForms 消息循环。
				return rawValue.ToString();
			}
		}

		protected override AccessibleObject CreateAccessibilityInstance()
		{
			return new A11yTrackBar.A11yTrackBarAccessibleObject(this);
		}

		private static bool ReadSwitch(string key, bool fallback)
		{
			try
			{
				string text = ConfigurationManager.AppSettings[key];
				bool parsed;
				if (!string.IsNullOrEmpty(text) && bool.TryParse(text.Trim(), out parsed))
				{
					return parsed;
				}
			}
			catch
			{
				// 配置读取失败按默认值处理，与 P1-10 的静默降级原则一致。
			}
			return fallback;
		}

		private sealed class A11yTrackBarAccessibleObject : Control.ControlAccessibleObject
		{
			private readonly A11yTrackBar _owner;

			public A11yTrackBarAccessibleObject(A11yTrackBar owner)
				: base(owner)
			{
				this._owner = owner;
			}

			/// <summary>角色保持滑块。读屏据此仍按滑块处理方向键，这里只换掉值的内容。</summary>
			public override AccessibleRole Role
			{
				get
				{
					return AccessibleRole.Slider;
				}
			}

			public override string Value
			{
				get
				{
					return this._owner.FormatValue(this._owner.Value);
				}
				set
				{
					// 刻意不接受写入：读屏若按文本回写（"50 分贝"）无法无损还原成原始刻度，
					// 写错会把滑块挪到错误位置。调整一律走方向键，由 TrackBar 自己处理。
				}
			}
		}
	}
}
