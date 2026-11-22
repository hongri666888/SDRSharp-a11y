using System;
using System.Drawing;
using System.Windows.Forms;
using SDRSharp.FrequencyEdit.Properties;

namespace SDRSharp.FrequencyEdit
{
	public sealed class FrequencyEdit : UserControl, IAccessibleEventSource
	{
		public event EventHandler FrequencyChanged;

		public event EventHandler<FrequencyChangingEventArgs> FrequencyChanging;

		/// <summary>
		/// P1.5：可访问角色覆盖。争渡在 AccessibleRole.Text 下把方向键当作"文本导航"，
		/// 每次导航都会停掉正在进行的朗读（实测在播报开始约 250ms 处截断语音）。
		/// 由宿主按 A11y.AccessibleRole 注入，默认 Text，与改动前完全一致。
		/// </summary>
		public static AccessibleRole RoleOverride = AccessibleRole.Text;

		/// <summary>
		/// P1.5：切位播报的强制延迟（毫秒）。大于 0 时切位播报推迟发出，
		/// 以避开读屏软件对方向键的即时处理。由宿主按 A11y.PositionDelayMs 注入，默认 0。
		/// </summary>
		public static int PositionDelayMs;

		/// <summary>
		/// 短播报期间临时使用的可访问角色，默认 None（读屏软件通常不对该角色附加角色名）。
		/// 事件型后备通道依赖焦点事件，读屏软件一定会在名称后附上角色名，
		/// 这里用更"安静"的角色把冗余压掉。为 null 表示不替换、沿用 RoleOverride。
		/// </summary>
		public static AccessibleRole? ShortAnnounceRole = new AccessibleRole?(AccessibleRole.None);

		/// <summary>
		/// 焦点进入时是否同样丢弃角色名（A11y.FocusDropRole）。默认 false：
		/// 角色参与争渡对方向键的处理（Text 角色会截断播报），焦点期间不轻易替换它。
		/// </summary>
		public static bool DropRoleOnFocus;

		/// <summary>
		/// 焦点进入时是否朗读 AccessibleDescription（操作说明）。默认 false，
		/// 让 Tab 进入的朗读与后续按键播报保持同一形式；打开则恢复整段说明。
		/// </summary>
		public static bool FocusReadDescription;

		/// <summary>
		/// 首次进入控件时附加的简短操作提示。整个进程只提示一次（退出软件重新进入才重新计一次），
		/// 让盲人用户第一次 Tab 到这里就知道这个框可以输入、可以调整；之后不再重复打扰。
		/// 空字符串表示不提示。由宿主按 A11y.FirstFocusHint 注入。
		/// </summary>
		public static string FirstFocusHint = "可编辑，上下光标调值，左右光标切位";

		public int StepSize
		{
			get
			{
				return this._stepSize;
			}
			set
			{
				this._stepSize = value;
			}
		}

		public bool DisableFrequencyEvents
		{
			get
			{
				return this._disableFrequencyEvents;
			}
			set
			{
				this._disableFrequencyEvents = value;
			}
		}

		public bool EntryModeActive
		{
			get
			{
				return this._currentEntryMode > EntryMode.None;
			}
		}

		public long Frequency
		{
			get
			{
				return this._frequency;
			}
			set
			{
				this._frequencyChangingEventArgs.Accept = true;
				this._frequencyChangingEventArgs.Frequency = value;
				if (!this._disableFrequencyEvents && this.FrequencyChanging != null)
				{
					this.FrequencyChanging(this, this._frequencyChangingEventArgs);
				}
				if (this._frequencyChangingEventArgs.Accept)
				{
					this._frequency = this._frequencyChangingEventArgs.Frequency;
					this.UpdateDigitsValues();
					if (!this._disableFrequencyEvents && this.FrequencyChanged != null)
					{
						this.FrequencyChanged(this, EventArgs.Empty);
					}
				}
			}
		}

		public FrequencyEdit()
		{
			this.DoubleBuffered = true;
			this.AutoSize = true;
			base.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			// 让控件可以通过 Tab 获得焦点（P1-2：焦点通路不再只依赖鼠标移入）
			base.SetStyle(ControlStyles.Selectable, true);
			this.TabStop = true;
			this._digitImages = Resources.Numbers;
			this._renderTimer.Interval = 30;
			this._renderTimer.Tick += this.renderTimer_Tick;
			this._renderTimer.Enabled = true;
			this.ConfigureComponent();
		}

		private void renderTimer_Tick(object sender, EventArgs e)
		{
			for (int i = 0; i < base.Controls.Count; i++)
			{
				if (base.Controls[i] is IRenderable)
				{
					((IRenderable)base.Controls[i]).Render();
				}
			}
		}

		private void ConfigureComponent()
		{
			this.BackColor = Color.Transparent;
			if (this._digitImages != null)
			{
				for (int i = 0; i < 12; i++)
				{
					if (this._digitControls[i] != null && base.Controls.Contains(this._digitControls[i]))
					{
						base.Controls.Remove(this._digitControls[i]);
						this._digitControls[i] = null;
					}
				}
				for (int j = 0; j < 12; j++)
				{
					if (this._separatorControls[j] != null && base.Controls.Contains(this._separatorControls[j]))
					{
						base.Controls.Remove(this._separatorControls[j]);
						this._separatorControls[j] = null;
					}
				}
				this.SplitDigitImages();
			}
			if (this._imageList.Images.Count == 0)
			{
				return;
			}
			int num = 0;
			int y = 0;
			int width = this._imageList.ImageSize.Width;
			int height = this._imageList.ImageSize.Height;
			for (int k = 11; k >= 0; k--)
			{
				if ((k + 1) % 3 == 0 && k != 11)
				{
					FrequencyEditSeparator frequencyEditSeparator = new FrequencyEditSeparator();
					int num2 = width / 2;
					int num3 = k / 3;
					frequencyEditSeparator.Image = this._imageList.Images[11];
					frequencyEditSeparator.Width = num2;
					frequencyEditSeparator.Height = height;
					frequencyEditSeparator.Location = new Point(num, y);
					// 子控件不参与 Tab 遍历，否则 Tab 会依次停在 15 个子窗口上
					frequencyEditSeparator.TabStop = false;
					base.Controls.Add(frequencyEditSeparator);
					this._separatorControls[num3] = frequencyEditSeparator;
					num += num2 + 2;
				}
				FrequencyEditDigit frequencyEditDigit = new FrequencyEditDigit(k);
				frequencyEditDigit.Location = new Point(num, y);
				frequencyEditDigit.OnDigitClick += this.DigitClickHandler;
				frequencyEditDigit.MouseLeave += this.DigitMouseLeave;
				frequencyEditDigit.Width = width;
				frequencyEditDigit.Height = height;
				frequencyEditDigit.ImageList = this._imageList;
				frequencyEditDigit.TabStop = false;
				base.Controls.Add(frequencyEditDigit);
				this._digitControls[k] = frequencyEditDigit;
				num += width + 2;
			}
			long num4 = 1L;
			for (int l = 0; l < 12; l++)
			{
				this._digitControls[l].Weight = num4;
				num4 *= 10L;
			}
			base.Height = height;
			this.UpdateDigitMask();
		}

		private void SplitDigitImages()
		{
			int height = this._digitImages.Height;
			int num = (int)Math.Round((double)((float)this._digitImages.Width / 11.5f));
			this._imageList.Images.Clear();
			this._imageList.ImageSize = new Size(num, height);
			int num2 = 0;
			Bitmap bitmap;
			for (int i = 0; i < 11; i++)
			{
				bitmap = new Bitmap(num, height);
				using (Graphics graphics = Graphics.FromImage(bitmap))
				{
					graphics.DrawImage(this._digitImages, new Rectangle(0, 0, num, height), new Rectangle(num2, 0, num, height), GraphicsUnit.Pixel);
				}
				num2 += num;
				this._imageList.Images.Add(bitmap);
			}
			bitmap = new Bitmap(num, height);
			using (Graphics graphics2 = Graphics.FromImage(bitmap))
			{
				graphics2.DrawImage(this._digitImages, new Rectangle(0, 0, num, height), new Rectangle(num2, 0, num / 2, height), GraphicsUnit.Pixel);
			}
			this._imageList.Images.Add(bitmap);
		}

		private void DigitClickHandler(object sender, FrequencyEditDigitClickEventArgs args)
		{
			if (this._currentEntryMode != EntryMode.None)
			{
				this.LeaveEntryMode();
				return;
			}
			FrequencyEditDigit frequencyEditDigit = (FrequencyEditDigit)sender;
			if (frequencyEditDigit != null)
			{
				this._newFrequency = this._frequency;
				if (args.Button == MouseButtons.Right)
				{
					this.ZeroDigits(frequencyEditDigit.DigitIndex);
				}
				else if (args.IsUpperHalf && this._frequency >= 0L)
				{
					this.IncrementDigit(frequencyEditDigit.DigitIndex, true);
				}
				else
				{
					this.DecrementDigit(frequencyEditDigit.DigitIndex, true);
				}
				if (this._newFrequency != this._frequency)
				{
					this._frequencyChangingEventArgs.Accept = true;
					this._frequencyChangingEventArgs.Frequency = this._newFrequency;
					if (!this._disableFrequencyEvents && this.FrequencyChanging != null)
					{
						this.FrequencyChanging(this, this._frequencyChangingEventArgs);
					}
					if (this._frequencyChangingEventArgs.Accept)
					{
						this._frequency = this._frequencyChangingEventArgs.Frequency;
						this.UpdateDigitsValues();
						if (!this._disableFrequencyEvents && this.FrequencyChanged != null)
						{
							this.FrequencyChanged(this, EventArgs.Empty);
							return;
						}
					}
					else
					{
						this.UpdateDigitsValues();
					}
				}
			}
		}

		private void IncrementDigit(int index, bool updateDigit)
		{
			FrequencyEditDigit frequencyEditDigit = this._digitControls[index];
			if (frequencyEditDigit != null)
			{
				int displayedDigit = frequencyEditDigit.DisplayedDigit;
				int num = (frequencyEditDigit.DisplayedDigit == 9) ? 0 : (frequencyEditDigit.DisplayedDigit + 1);
				long newFrequency = this._newFrequency - (long)displayedDigit * frequencyEditDigit.Weight + (long)num * frequencyEditDigit.Weight;
				if (updateDigit)
				{
					frequencyEditDigit.DisplayedDigit = num;
				}
				this._newFrequency = newFrequency;
				if (displayedDigit == 9 && index < 11)
				{
					this.IncrementDigit(index + 1, updateDigit);
				}
			}
		}

		private void DecrementDigit(int index, bool updateDigit)
		{
			FrequencyEditDigit frequencyEditDigit = this._digitControls[index];
			if (frequencyEditDigit != null)
			{
				int displayedDigit = frequencyEditDigit.DisplayedDigit;
				int num = (frequencyEditDigit.DisplayedDigit == 0) ? 9 : (frequencyEditDigit.DisplayedDigit - 1);
				long newFrequency = this._newFrequency - (long)displayedDigit * frequencyEditDigit.Weight + (long)num * frequencyEditDigit.Weight;
				if (updateDigit)
				{
					frequencyEditDigit.DisplayedDigit = num;
				}
				this._newFrequency = newFrequency;
				if (displayedDigit == 0 && index < 11 && (double)this._newFrequency > Math.Pow(10.0, (double)(index + 1)))
				{
					this.DecrementDigit(index + 1, updateDigit);
				}
			}
		}

		private void ZeroDigits(int index)
		{
			for (int i = 0; i <= index; i++)
			{
				this._digitControls[i].DisplayedDigit = 0;
			}
			long num = (long)Math.Pow(10.0, (double)(index + 1));
			this._newFrequency = this._newFrequency / num * num;
		}

		private void UpdateDigitsValues()
		{
			if (this._digitControls[0] == null)
			{
				return;
			}
			long num = this._frequency;
			for (int i = 11; i >= 0; i--)
			{
				long num2 = num / this._digitControls[i].Weight;
				this._digitControls[i].DisplayedDigit = (int)num2;
				num -= (long)this._digitControls[i].DisplayedDigit * this._digitControls[i].Weight;
			}
			this.UpdateDigitMask();
		}

		private void UpdateDigitMask()
		{
			long frequency = this._frequency;
			if (frequency >= 0L)
			{
				for (int i = 1; i < 12; i++)
				{
					if ((i + 1) % 3 == 0 && i != 11)
					{
						int num = i / 3;
						if (this._separatorControls[num] != null)
						{
							this._separatorControls[num].Masked = (this._digitControls[i + 1].Weight > frequency);
						}
					}
					if (this._digitControls[i] != null)
					{
						this._digitControls[i].Masked = (this._digitControls[i].Weight > frequency);
					}
				}
			}
		}

		private void DigitMouseLeave(object sender, EventArgs e)
		{
			// P1-3：由键盘进入入口模式时，鼠标误移出不应丢弃正在输入的内容
			if (this._keyboardEntry)
			{
				return;
			}
			if (!base.ClientRectangle.Contains(base.PointToClient(Control.MousePosition)) && this._currentEntryMode != EntryMode.None)
			{
				this.AbortEntryMode();
			}
		}

		protected override void OnMouseLeave(EventArgs e)
		{
			base.OnMouseLeave(e);
			if (this._keyboardEntry)
			{
				return;
			}
			if (!base.ClientRectangle.Contains(base.PointToClient(Control.MousePosition)) && this._currentEntryMode != EntryMode.None)
			{
				this.AbortEntryMode();
			}
		}

		/// <summary>
		/// P1.5（V-11 修复）：焦点进入只刷新可访问名称，不再建立编辑位、不解除掩码、不加高亮。
		/// 鼠标点击同样会触发 OnEnter，此前在这里建状态会把鼠标路径一起污染
		/// （点一下就把掩码高位全显示、多出高亮框、并让"移出即放弃编辑"失效）。
		/// 编辑位与高亮改由首次方向键触发 EnterArrowMode() 时建立，键盘路径不受损；
		/// 代价是焦点刚进入时视觉上没有位高亮，直到第一次按键——面向盲人无验收影响（V-2 记为纯听觉项）。
		/// </summary>
		protected override void OnEnter(EventArgs e)
		{
			base.OnEnter(e);
			// 名称内容已在 WM_SETFOCUS 里按"是否首次"决定好，这里原样再设一次，
			// 兼容"焦点事件晚于 OnEnter 才查询属性"的时序；设完即清，不影响后续播报。
			this.UpdateAccessibleName(this._focusDetail);
			this._focusDetail = string.Empty;
		}

		protected override void OnLeave(EventArgs e)
		{
			if (this._currentEntryMode != EntryMode.None)
			{
				// 焦点离开即提交，避免用户以为已确认而实际未生效
				this.LeaveEntryMode();
			}
			else if (this._digitControls[this._editModePosition] != null)
			{
				this._digitControls[this._editModePosition].Highlight = false;
				this.UpdateDigitsValues();
			}
			this._keyboardEntry = false;
			base.OnLeave(e);
		}

		private long GetFrequencyValue()
		{
			long num = 0L;
			for (int i = 0; i < this._digitControls.Length; i++)
			{
				num += this._digitControls[i].Weight * (long)this._digitControls[i].DisplayedDigit;
			}
			return num;
		}

		private void SetFrequencyValue(long newFrequency)
		{
			if (newFrequency != this._frequency)
			{
				this._frequencyChangingEventArgs.Accept = true;
				this._frequencyChangingEventArgs.Frequency = newFrequency;
				if (!this._disableFrequencyEvents && this.FrequencyChanging != null)
				{
					this.FrequencyChanging(this, this._frequencyChangingEventArgs);
				}
				if (this._frequencyChangingEventArgs.Accept)
				{
					this._frequency = this._frequencyChangingEventArgs.Frequency;
					this.UpdateDigitsValues();
					if (!this._disableFrequencyEvents && this.FrequencyChanged != null)
					{
						this.FrequencyChanged(this, EventArgs.Empty);
					}
				}
			}
		}

		private void EnterDirectMode()
		{
			if (this._changingEntryMode)
			{
				return;
			}
			this._changingEntryMode = true;
			int num = this.ResolveEntryPosition();
			for (int i = 0; i < this._digitControls.Length; i++)
			{
				if (this._digitControls[i] != null)
				{
					this._digitControls[i].Masked = false;
					this._digitControls[i].Highlight = false;
				}
			}
			this._editModePosition = num;
			if (this._digitControls[num] != null)
			{
				this._digitControls[num].Highlight = true;
			}
			this.ZeroDigits(this._digitControls.Length - 1);
			this._currentEntryMode = EntryMode.Direct;
			this._changingEntryMode = false;
		}

		private int ResolveEntryPosition()
		{
			int num = this._lastEditModePosition;
			for (int i = 0; i < this._digitControls.Length; i++)
			{
				if (this._digitControls[i] != null && this._digitControls[i].CursorInside)
				{
					num = i;
					break;
				}
			}
			if (num < 0 || num >= this._digitControls.Length)
			{
				num = 0;
			}
			return num;
		}

		private bool DirectModeHandler(KeyEventArgs args)
		{
			Keys keyCode = args.KeyCode;
			if (keyCode >= Keys.D0 && keyCode <= Keys.D9)
			{
				return this.ApplyDirectDigit(keyCode - Keys.D0);
			}
			if (keyCode >= Keys.NumPad0 && keyCode <= Keys.NumPad9)
			{
				return this.ApplyDirectDigit(keyCode - Keys.NumPad0);
			}
			switch (keyCode)
			{
			case Keys.Left:
				if (this._editModePosition < this._digitControls.Length - 1)
				{
					this.SetEditPosition(this._editModePosition + 1, true);
				}
				else
				{
					this.AnnouncePosition();
				}
				return true;
			case Keys.Right:
				if (this._editModePosition > 0)
				{
					this.SetEditPosition(this._editModePosition - 1, true);
				}
				else
				{
					this.AnnouncePosition();
				}
				return true;
			case Keys.PageUp:
				return this.JumpGroup(1);
			case Keys.PageDown:
			case Keys.Decimal:
			case Keys.OemPeriod:
				return this.JumpGroup(-1);
			case Keys.Back:
				this._digitControls[this._editModePosition].DisplayedDigit = 0;
				if (this._editModePosition < this._digitControls.Length - 1)
				{
					this.SetEditPosition(this._editModePosition + 1, false);
				}
				return true;
			case Keys.Return:
				this.LeaveEntryMode();
				this.AnnounceValue();
				return true;
			case Keys.Escape:
				this.AbortEntryMode();
				this.AnnounceCancelled();
				return true;
			default:
				return false;
			}
		}

		private bool ApplyDirectDigit(int digit)
		{
			this._digitControls[this._editModePosition].DisplayedDigit = digit;
			string text = PositionNames[this._editModePosition] + " " + digit;
			if (this._editModePosition > 0)
			{
				this.SetEditPosition(this._editModePosition - 1, false);
			}
			else
			{
				this.LeaveEntryMode();
			}
			this.UpdateAccessibleName(text);
			this.Speak(text, true);
			return true;
		}

		private void EnterArrowMode()
		{
			if (this._changingEntryMode)
			{
				return;
			}
			this._changingEntryMode = true;
			int num = this.ResolveEntryPosition();
			for (int i = 0; i < this._digitControls.Length; i++)
			{
				if (this._digitControls[i] != null)
				{
					this._digitControls[i].Masked = false;
					this._digitControls[i].Highlight = (i == num);
				}
			}
			this._editModePosition = num;
			this._lastEditModePosition = num;
			this._currentEntryMode = EntryMode.Arrow;
			this._changingEntryMode = false;
		}

		private bool ArrowModeHandler(KeyEventArgs args)
		{
			switch (args.KeyCode)
			{
			case Keys.Left:
				if (this._editModePosition < this._digitControls.Length - 1)
				{
					this.SetEditPosition(this._editModePosition + 1, true);
				}
				else
				{
					this.AnnouncePosition();
				}
				return true;
			case Keys.Right:
				if (this._editModePosition > 0)
				{
					this.SetEditPosition(this._editModePosition - 1, true);
				}
				else
				{
					this.AnnouncePosition();
				}
				return true;
			case Keys.PageUp:
				return this.JumpGroup(1);
			case Keys.PageDown:
				return this.JumpGroup(-1);
			case Keys.Up:
				this._newFrequency = this._frequency;
				this.IncrementDigit(this._editModePosition, false);
				this.SetFrequencyValue(this._newFrequency);
				this.AnnounceDigit();
				return true;
			case Keys.Down:
				this._newFrequency = this._frequency;
				this.DecrementDigit(this._editModePosition, false);
				this.SetFrequencyValue(this._newFrequency);
				this.AnnounceDigit();
				return true;
			case Keys.Back:
				this._newFrequency = this._frequency;
				this._digitControls[this._editModePosition].DisplayedDigit = 0;
				this.SetFrequencyValue(this.GetFrequencyValue());
				this.AnnounceDigit();
				return true;
			case Keys.Delete:
				this._newFrequency = this._frequency;
				this.ZeroDigits(this._editModePosition);
				this.SetFrequencyValue(this._newFrequency);
				this.AnnounceDigit();
				return true;
			case Keys.Return:
				this.LeaveEntryMode();
				this.AnnounceValue();
				return true;
			case Keys.Escape:
				this.AbortEntryMode();
				this.AnnounceCancelled();
				return true;
			default:
				return false;
			}
		}

		private bool JumpGroup(int direction)
		{
			int num = this._editModePosition + direction * 3;
			if (num < 0)
			{
				num = 0;
			}
			if (num > this._digitControls.Length - 1)
			{
				num = this._digitControls.Length - 1;
			}
			this.SetEditPosition(num, true);
			return true;
		}

		private void AbortEntryMode()
		{
			if (this._changingEntryMode)
			{
				return;
			}
			this._changingEntryMode = true;
			this._digitControls[this._editModePosition].Highlight = false;
			this.UpdateDigitsValues();
			this._lastEditModePosition = this._editModePosition;
			this._currentEntryMode = EntryMode.None;
			this._changingEntryMode = false;
		}

		private void LeaveEntryMode()
		{
			if (this._changingEntryMode)
			{
				return;
			}
			this._changingEntryMode = true;
			this._digitControls[this._editModePosition].Highlight = false;
			if (this._currentEntryMode == EntryMode.Direct)
			{
				long frequencyValue = this.GetFrequencyValue();
				this.SetFrequencyValue(frequencyValue);
			}
			this._lastEditModePosition = this._editModePosition;
			this._currentEntryMode = EntryMode.None;
			this._changingEntryMode = false;
		}

		private bool DigitKeyHandler(KeyEventArgs args)
		{
			if (this._changingEntryMode)
			{
				return false;
			}
			Keys keyCode = args.KeyCode;
			// P1-4：Tab 一律交出焦点，不再被控件内部吃掉
			if (keyCode == Keys.Tab)
			{
				if (this._currentEntryMode != EntryMode.None)
				{
					this.LeaveEntryMode();
				}
				return false;
			}
			// P1.5：键盘通路标志只由键盘按键置位（不能在 OnEnter 里置位，否则鼠标点击也会打开它）。
			// 作用仅是让"鼠标移出即放弃编辑"的逻辑在键盘编辑期间不误触发。
			this._keyboardEntry = true;
			if (keyCode == Keys.Space)
			{
				this.AnnounceValue();
				return true;
			}
			if (this._currentEntryMode == EntryMode.Direct)
			{
				return this.DirectModeHandler(args);
			}
			if (this._currentEntryMode == EntryMode.Arrow)
			{
				return this.ArrowModeHandler(args);
			}
			if ((keyCode >= Keys.D0 && keyCode <= Keys.D9) || (keyCode >= Keys.NumPad0 && keyCode <= Keys.NumPad9))
			{
				this.EnterDirectMode();
				return this.DirectModeHandler(args);
			}
			if (keyCode == Keys.Up || keyCode == Keys.Down || keyCode == Keys.Left || keyCode == Keys.Right || keyCode == Keys.PageUp || keyCode == Keys.PageDown)
			{
				this.EnterArrowMode();
				return this.ArrowModeHandler(args);
			}
			if (keyCode == Keys.Return)
			{
				this.AnnounceValue();
				return true;
			}
			if (keyCode == Keys.Escape)
			{
				return true;
			}
			if (args.Modifiers == Keys.Control)
			{
				if (keyCode == Keys.C)
				{
					Clipboard.SetText(string.Format("{0}", this.GetFrequencyValue()), TextDataFormat.Text);
					return true;
				}
				if (keyCode == Keys.V)
				{
					long frequencyValue = 0L;
					if (long.TryParse(Clipboard.GetText(), out frequencyValue))
					{
						this.SetFrequencyValue(frequencyValue);
						this.AnnounceValue();
					}
					return true;
				}
			}
			return false;
		}

		private void SetEditPosition(int position, bool announce)
		{
			if (position < 0 || position >= this._digitControls.Length)
			{
				return;
			}
			if (this._digitControls[this._editModePosition] != null)
			{
				this._digitControls[this._editModePosition].Highlight = false;
			}
			this._editModePosition = position;
			this._lastEditModePosition = position;
			if (this._digitControls[position] != null)
			{
				this._digitControls[position].Highlight = true;
			}
			if (announce)
			{
				this.AnnouncePosition();
			}
		}

		private void AnnouncePosition()
		{
			string text = PositionNames[this._editModePosition];
			this.UpdateAccessibleName(text);
			// P1.5：可配置延迟，用于避开读屏软件对方向键的即时处理造成的截断。
			if (this._announcer != null && FrequencyEdit.PositionDelayMs > 0)
			{
				this._announcer.AnnounceDelayed(text, FrequencyEdit.PositionDelayMs);
				return;
			}
			this.Speak(text, false);
		}

		private void AnnounceDigit()
		{
			int displayedDigit = this._digitControls[this._editModePosition].DisplayedDigit;
			string text = PositionNames[this._editModePosition] + " " + displayedDigit.ToString();
			this.UpdateAccessibleName(text);
			this.Speak(text, true);
		}

		private void AnnounceValue()
		{
			string spokenValue = this.GetSpokenValue();
			this.UpdateAccessibleName(string.Empty);
			this.Speak(spokenValue, false);
		}

		private void AnnounceCancelled()
		{
			string spokenValue = this.GetSpokenValue();
			this.UpdateAccessibleName("已取消");
			this.Speak("已取消，" + spokenValue, false);
		}

		private void UpdateAccessibleName(string detail)
		{
			string text = "频率 " + this.GetSpokenValue();
			if (!string.IsNullOrEmpty(detail))
			{
				text = text + "，" + detail;
			}
			this.AccessibleName = text;
		}

		internal string GetSpokenValue()
		{
			if (this._announcer != null)
			{
				return this._announcer.FormatFrequency(this._frequency);
			}
			return this._frequency.ToString() + "赫兹";
		}

		private void Speak(string text, bool debounce)
		{
			if (this._announcer != null)
			{
				this._announcer.Announce(text, debounce);
				return;
			}
			try
			{
				this.AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
			}
			catch (Exception)
			{
			}
		}

		/// <summary>
		/// 实现 IAccessibleEventSource。AccessibilityNotifyClients 是 Control 的
		/// protected 成员，只有派生类内部能调用，因此由控件自己把这一能力暴露出去，
		/// 供宿主项目的播报层在后备通道中使用。
		/// </summary>
		public void NotifyAccessibilityEvent(AccessibleEvents accEvent, int childId)
		{
			try
			{
				this.AccessibilityNotifyClients(accEvent, childId);
			}
			catch (Exception)
			{
			}
		}

		/// <summary>
		/// 进入短播报状态。把名称换成要念的那句话，值和说明一律置空，
		/// 于是事件型后备通道下读屏软件只念"这句话 + 角色"，不再重复整串频率与操作说明。
		/// </summary>
		public void BeginShortAnnouncement(string text)
		{
			try
			{
				this._shortAnnouncementActive = true;
				this._shortRoleActive = true;
				this._descriptionMuted = true;
				this.AccessibleName = text;
			}
			catch (Exception)
			{
			}
		}

		/// <summary>
		/// 退出短播报状态，名称还原为"频率 + 当前值"的常规形式。
		/// </summary>
		public void EndShortAnnouncement()
		{
			try
			{
				if (!this._shortAnnouncementActive && !this._shortRoleActive && !this._descriptionMuted)
				{
					return;
				}
				this._shortAnnouncementActive = false;
				this._shortRoleActive = false;
				this._descriptionMuted = false;
				this.UpdateAccessibleName(string.Empty);
			}
			catch (Exception)
			{
			}
		}

		/// <summary>
		/// 焦点进入时先置"屏蔽细节"标志，让读屏软件的焦点朗读只剩名称。
		/// 必须早于 base.WndProc：框架的焦点事件就在基类里发出，读屏随即查询属性。
		/// WM_SETFOCUS = 0x0007，WM_KILLFOCUS = 0x0008。
		/// </summary>
		protected override void WndProc(ref Message m)
		{
			if (m.Msg == 7)
			{
				this._shortAnnouncementActive = true;
				this._shortRoleActive = FrequencyEdit.DropRoleOnFocus;
				this._descriptionMuted = !FrequencyEdit.FocusReadDescription;
				// 首次进入的提示必须在这里决定并立刻写进名称：焦点事件在 base 内发出，
				// 读屏可能当场就查名称，放到 OnEnter 会晚一步。
				// 提示只在本次进程内出现一次；之后 _focusDetail 恒为空，名称仍是"频率 xxx"。
				this._focusDetail = string.Empty;
				if (!FrequencyEdit._firstFocusHintShown && !string.IsNullOrEmpty(FrequencyEdit.FirstFocusHint))
				{
					FrequencyEdit._firstFocusHintShown = true;
					this._focusDetail = FrequencyEdit.FirstFocusHint;
				}
				this.UpdateAccessibleName(this._focusDetail);
			}
			base.WndProc(ref m);
			if (m.Msg == 8)
			{
				this.EndShortAnnouncement();
			}
		}

		protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
		{
			if (msg.Msg == 256 || msg.Msg == 260)
			{
				return this.DigitKeyHandler(new KeyEventArgs(keyData));
			}
			return base.ProcessCmdKey(ref msg, keyData);
		}

		/// <summary>
		/// P1-5：暴露可读取值。屏蔽 15 个子窗口，避免读屏软件遍历到一堆空节点。
		/// </summary>
		protected override AccessibleObject CreateAccessibilityInstance()
		{
			return new FrequencyEdit.FrequencyEditAccessibleObject(this);
		}

		private sealed class FrequencyEditAccessibleObject : Control.ControlAccessibleObject
		{
			private readonly FrequencyEdit _owner;

			public FrequencyEditAccessibleObject(FrequencyEdit owner)
				: base(owner)
			{
				this._owner = owner;
			}

			public override AccessibleRole Role
			{
				get
				{
					// 短播报期间换成更安静的角色，减少"名称 + 角色"里的角色冗余。
					if (this._owner._shortRoleActive && FrequencyEdit.ShortAnnounceRole.HasValue)
					{
						return FrequencyEdit.ShortAnnounceRole.Value;
					}
					return FrequencyEdit.RoleOverride;
				}
			}

			public override string Value
			{
				get
				{
					// 短播报期间不报值：念的这句话本身已经含了需要的全部信息。
					if (this._owner._shortAnnouncementActive)
					{
						return string.Empty;
					}
					return this._owner.GetSpokenValue();
				}
				set
				{
				}
			}

			public override string Description
			{
				get
				{
					if (this._owner._descriptionMuted)
					{
						return string.Empty;
					}
					string text = this._owner.AccessibleDescription;
					if (string.IsNullOrEmpty(text))
					{
						text = "上下光标调整数值，左右光标切换位，空格朗读，回车确认，Tab 移出";
					}
					return text;
				}
			}

			public override int GetChildCount()
			{
				return 0;
			}

			public override AccessibleObject GetChild(int index)
			{
				return null;
			}
		}

		private const int DigitCount = 12;

		private const int DigitImageSplitCount = 12;

		private const int DigitSeperatorCount = 12;

		private readonly FrequencyEditDigit[] _digitControls = new FrequencyEditDigit[12];

		private readonly FrequencyEditSeparator[] _separatorControls = new FrequencyEditSeparator[12];

		private readonly ImageList _imageList = new ImageList();

		private readonly Image _digitImages;

		private readonly Timer _renderTimer = new Timer();

		private readonly FrequencyChangingEventArgs _frequencyChangingEventArgs = new FrequencyChangingEventArgs();

		private long _frequency;

		private long _newFrequency;

		private int _stepSize;

		private int _editModePosition;

		private bool _changingEntryMode;

		private bool _disableFrequencyEvents;

		private EntryMode _currentEntryMode;

		private IFrequencyAnnouncer _announcer;

		private int _lastEditModePosition;

		private bool _keyboardEntry;

		// 事件型后备通道的"短播报"状态：置位期间可访问对象的 Value / Description 返回空，
		// 使读屏软件收到焦点事件时只念临时替换后的名称，不再拖上整串值与操作说明。
		private bool _shortAnnouncementActive;

		// 是否同时把可访问角色换成 ShortAnnounceRole。只有事件型后备通道与
		// A11y.FocusDropRole 打开时才会置位；其余时候角色保持 RoleOverride。
		private bool _shortRoleActive;

		// 说明文本（操作说明）是否静音。与 _shortAnnouncementActive 分开，
		// 这样焦点进入时可以选择保留说明，而后备通道的短播报始终不念说明。
		private bool _descriptionMuted;

		// 本次焦点进入要附加到名称后的细节：首次为提示串，其余为空。
		// 在 WM_SETFOCUS 里决定、OnEnter 里消费，保证读屏无论何时查询都拿到同一内容。
		private string _focusDetail = string.Empty;

		// 首次进入提示是否已经念过。用静态字段表达"整个进程只提示一次"：
		// 关闭软件重新进入才会重置，符合"未重启前无需重复提示"的要求。
		private static bool _firstFocusHintShown;

		private static readonly string[] PositionNames = new string[]
		{
			"赫兹个位",
			"赫兹十位",
			"赫兹百位",
			"千赫个位",
			"千赫十位",
			"千赫百位",
			"兆赫个位",
			"兆赫十位",
			"兆赫百位",
			"吉赫个位",
			"吉赫十位",
			"吉赫百位"
		};

		/// <summary>
		/// 播报出口，由宿主注入。为 null 时控件静默工作（设计期与未注入时均安全）。
		/// </summary>
		public IFrequencyAnnouncer Announcer
		{
			get
			{
				return this._announcer;
			}
			set
			{
				this._announcer = value;
			}
		}
	}
}
