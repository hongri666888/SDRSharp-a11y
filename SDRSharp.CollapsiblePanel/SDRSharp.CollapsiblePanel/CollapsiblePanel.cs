using SDRSharp.CollapsiblePanel.Properties;
using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace SDRSharp.CollapsiblePanel
{
	[DesignTimeVisible(true)]
	[Category("Containers")]
	[Description("Visual Studio like Collapsible Panel")]
	[Designer(typeof(CollapsiblePanelDesigner))]
	public class CollapsiblePanel : UserControl
	{
		private bool _autoHeight;

		private PanelStateOptions _panelState = PanelStateOptions.Expanded;

		private CollapsiblePanel _nextPanel;

		private IContainer components;

		private Panel titlePanel;

		private PictureBox togglingImage;

		private ImageList collapsiblePanelImageList;

		private Label lblPanelTitle;

		private ContentPanel contentPanel;

		private TableLayoutPanel titleTableLayoutPanel;

		// 键盘操作提示全进程只出现一次，而且必须以"面板真的收到焦点"为前提。
		// 不能只靠"第一次查询 Description 就算用掉"：读屏在启动时会遍历整棵对象树
		// 挨个取名称和说明，那样这句提示会在启动瞬间被无声消耗掉，
		// 用户第一次 Tab 进来反而听不到。所以用 WM_SETFOCUS 把 _hintArmed 打开。
		private static bool _hintArmed;

		// 提示给出的时刻，DateTime.MinValue 表示尚未给出。
		// 留 600ms 窗口是为了兼容读屏分两次取值（先取长度再取内容），
		// 超过窗口后一律返回空串，实现"只提示一次不重复"。
		private static DateTime _hintGivenAt = DateTime.MinValue;

		[Description("Gets or sets panel title")]
		[DisplayName("Panel Title")]
		[Category("Collapsible Panel")]
		public string PanelTitle
		{
			get
			{
				return this.lblPanelTitle.Text;
			}
			set
			{
				this.lblPanelTitle.Text = value;
			}
		}

		[DefaultValue(typeof(PanelStateOptions), "Expanded")]
		[Description("Gets or sets current panel state")]
		[DisplayName("Panel State")]
		[Category("Collapsible Panel")]
		public PanelStateOptions PanelState
		{
			get
			{
				return this._panelState;
			}
			set
			{
				this._panelState = value;
				this.UpdateState();
			}
		}

		[Category("Collapsible Panel")]
		[Description("Gets or sets the panel to be located beneath this panel")]
		public CollapsiblePanel NextPanel
		{
			get
			{
				return this._nextPanel;
			}
			set
			{
				this._nextPanel = value;
				this.MoveNextPanel();
			}
		}

		[Category("Appearance")]
		[DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
		public ContentPanel Content
		{
			get
			{
				return this.contentPanel;
			}
		}

		/// <summary>
		/// 当前是否处于收起状态。供宿主判断该念"已展开"还是"已收起"。
		/// </summary>
		[Browsable(false)]
		public bool IsCollapsed
		{
			get
			{
				return this._panelState == PanelStateOptions.Collapsed;
			}
		}

		/// <summary>
		/// 键盘（左右光标 / 回车 / 空格）改变展开状态后触发，供宿主播报状态。
		/// 鼠标点击标题条不会触发，鼠标交互保持原样。
		/// </summary>
		public event EventHandler PanelStateChanged;

		public bool AutoHeight
		{
			get
			{
				return this._autoHeight;
			}
			set
			{
				if (this._autoHeight != value)
				{
					this._autoHeight = value;
					this.UpdateState();
				}
			}
		}

		public CollapsiblePanel()
		{
			this.InitializeComponent();
			// 无障碍：标题条原本只有鼠标能点，键盘完全进不去。
			// 让面板本身可以被 Tab 选中，再用左右光标开合（见 ProcessDialogKey/OnKeyDown）。
			base.SetStyle(ControlStyles.Selectable, true);
			this.TabStop = true;
			// 内部的标题条与内容面板不参与 Tab：它们没有内容可念，若被当成停留点
			// 就会出现"停一下但什么都不念"的空档，表现为焦点落点忽前忽后。
			this.titlePanel.TabStop = false;
			this.titleTableLayoutPanel.TabStop = false;
			this.contentPanel.TabStop = false;
			this.titleTableLayoutPanel.Paint += this.TitleBar_Paint;
			base.Load += this.CollapsiblePanel_Load;
			base.SizeChanged += this.CollapsiblePanel_SizeChanged;
			base.LocationChanged += this.CollapsiblePanel_LocationChanged;
			// 面板内的子控件（数字框、滑杆、下拉框）会把左右光标当自己的输入键吃掉，
			// 父容器的 OnKeyDown 就收不到了。装一个全局消息过滤器，在按键分发之前
			// 判断焦点是否落在本面板内部，是就由面板处理左/右光标。
			CollapsiblePanel.EnsureKeyFilter();
		}

		/// <summary>
		/// 方向键默认会被对话框导航吃掉，这里声明左右方向键属于本控件的输入键，
		/// 否则 OnKeyDown 收不到。
		/// </summary>
		protected override bool IsInputKey(Keys keyData)
		{
			Keys keys = keyData & Keys.KeyCode;
			if (keys == Keys.Left || keys == Keys.Right)
			{
				return true;
			}
			return base.IsInputKey(keyData);
		}

		protected override void OnKeyDown(KeyEventArgs e)
		{
			base.OnKeyDown(e);
			if (e.Handled)
			{
				return;
			}
			switch (e.KeyCode)
			{
			case Keys.Left:
				this.ApplyKeyboardState(PanelStateOptions.Collapsed);
				e.Handled = true;
				break;
			case Keys.Right:
				this.ApplyKeyboardState(PanelStateOptions.Expanded);
				e.Handled = true;
				break;
			case Keys.Enter:
			case Keys.Space:
				this.ApplyKeyboardState(this._panelState == PanelStateOptions.Collapsed ? PanelStateOptions.Expanded : PanelStateOptions.Collapsed);
				e.Handled = true;
				break;
			}
		}

		/// <summary>
		/// 状态没变就什么都不做，避免按左键到顶时反复刷新布局与播报。
		/// </summary>
		private void ApplyKeyboardState(PanelStateOptions state)
		{
			if (this._panelState == state)
			{
				return;
			}
			this._panelState = state;
			this.UpdateState();
			this.titleTableLayoutPanel.Invalidate();
			EventHandler handler = this.PanelStateChanged;
			if (handler != null)
			{
				handler(this, EventArgs.Empty);
			}
		}

		// 全局只装一个过滤器，所有折叠面板共用；它不持有面板实例，
		// 只按当前焦点所在控件向上找宿主面板，所以面板销毁也不需要摘除。
		private static CollapsiblePanelKeyFilter _keyFilter;

		private static void EnsureKeyFilter()
		{
			if (CollapsiblePanel._keyFilter == null)
			{
				CollapsiblePanel._keyFilter = new CollapsiblePanelKeyFilter();
				Application.AddMessageFilter(CollapsiblePanel._keyFilter);
			}
		}

		/// <summary>
		/// 从任意控件向上找它所在的折叠面板；不在任何面板里则返回 null。
		/// </summary>
		private static CollapsiblePanel FindHostPanel(Control control)
		{
			while (control != null)
			{
				CollapsiblePanel collapsiblePanel = control as CollapsiblePanel;
				if (collapsiblePanel != null)
				{
					return collapsiblePanel;
				}
				control = control.Parent;
			}
			return null;
		}

		/// <summary>
		/// 判断当前焦点控件是否自带左右键语义。是则把左右键交还给它，面板不接管，
		/// 做到"在哪里操作就调哪个参数"：单选组左右切项、滑杆左右调值、展开的下拉
		/// 左右移动列表，互不干扰。其余控件（复选框、数字框、按钮等）左右键无原生
		/// 用途，仍由面板做展开/收起。
		/// </summary>
		private static bool NeedsArrowKeys(Control control)
		{
			while (control != null)
			{
				if (control is RadioButton || control is TrackBar)
				{
					return true;
				}
				ComboBox comboBox = control as ComboBox;
				if (comboBox != null && comboBox.DroppedDown)
				{
					return true;
				}
				// 走到面板边界就停：面板本身要接管左右键，不能一路追到窗体。
				if (control is CollapsiblePanel)
				{
					break;
				}
				control = control.Parent;
			}
			return false;
		}

		/// <summary>
		/// 面板内部按下左/右光标的统一出口。返回 true 表示这次按键已被面板消费。
		/// 已展开时按左光标收起，已收起时按右光标展开；方向相反或状态不变则不处理，
		/// 让按键照旧落到子控件上（例如面板已展开时按右光标没有可做的动作）。
		/// </summary>
		private bool HandleArrowKey(bool isLeft)
		{
			if (isLeft)
			{
				if (this._panelState != PanelStateOptions.Expanded)
				{
					return false;
				}
				this.ApplyKeyboardState(PanelStateOptions.Collapsed);
			}
			else
			{
				if (this._panelState != PanelStateOptions.Collapsed)
				{
					return false;
				}
				this.ApplyKeyboardState(PanelStateOptions.Expanded);
			}
			// 收起会把内容面板隐藏，焦点若还在子控件上就会掉出面板；展开时焦点也可能
			// 停在某个子控件上。两种方向都统一把焦点收回到标题条，Tab 的起点才是固定的。
			// 读屏这时念的是"信号源，已收起/已展开"，落点也确实是标题条。
			if (!base.Focused)
			{
				this.Focus();
			}
			return true;
		}

		/// <summary>
		/// 在按键分发之前拦左/右光标：子控件的 IsInputKey 会把方向键当自己的输入键，
		/// 父容器的 OnKeyDown 根本收不到，所以只能在这一层拦。
		/// 只处理焦点确实落在某个折叠面板内部的按键，其余一律放行。
		/// </summary>
		private sealed class CollapsiblePanelKeyFilter : IMessageFilter
		{
			private const int WM_KEYDOWN = 256;

			private const int VK_LEFT = 0x25;

			private const int VK_RIGHT = 0x27;

			public bool PreFilterMessage(ref Message m)
			{
				if (m.Msg != WM_KEYDOWN)
				{
					return false;
				}
				int num = (int)m.WParam;
				if (num != VK_LEFT && num != VK_RIGHT)
				{
					return false;
				}
				// 带修饰键时交回系统处理（如 Ctrl+左光标这类编辑习惯）。
				if (Control.ModifierKeys != Keys.None)
				{
					return false;
				}
				Control control = Control.FromHandle(m.HWnd);
				if (control == null)
				{
					return false;
				}
				CollapsiblePanel collapsiblePanel = CollapsiblePanel.FindHostPanel(control);
				if (collapsiblePanel == null)
				{
					return false;
				}
				// 控件自己有左右键语义时，按键交给控件，面板不抢。
				// 这样"在哪里操作就调哪个参数"：单选组能用左右切项、滑杆能用左右调值，
				// 其余不支持左右键的控件上，左右键仍然归面板做展开/收起。
				if (CollapsiblePanel.NeedsArrowKeys(control))
				{
					return false;
				}
				return collapsiblePanel.HandleArrowKey(num == VK_LEFT);
			}
		}

		private void TitleBar_Paint(object sender, PaintEventArgs e)
		{
			// 键盘聚焦时在标题条上画虚线框，低视力用户也能看出当前停在哪一块。
			// 挂在表格布局上而不是标题面板上：表格布局铺满标题条，画在它上面才看得见。
			if (!base.Focused)
			{
				return;
			}
			Rectangle rectangle = this.titleTableLayoutPanel.ClientRectangle;
			rectangle.Inflate(-1, -1);
			ControlPaint.DrawFocusRectangle(e.Graphics, rectangle);
		}

		// 焦点消息要在 base.WndProc 之前处理：读屏是在焦点事件发出的当下就来
		// 查询名称和说明的，等到 OnEnter 再置位就晚了一拍。
		protected override void WndProc(ref Message m)
		{
			if (m.Msg == 7) // WM_SETFOCUS
			{
				CollapsiblePanel._hintArmed = true;
			}
			base.WndProc(ref m);
		}

		protected override void OnEnter(EventArgs e)
		{
			// 与 WndProc 互为兜底：无论走哪条路径进入面板，都要允许给出那句提示。
			CollapsiblePanel._hintArmed = true;
			base.OnEnter(e);
			this.titleTableLayoutPanel.Invalidate();
		}

		protected override void OnLeave(EventArgs e)
		{
			base.OnLeave(e);
			this.titleTableLayoutPanel.Invalidate();
		}

		private void CollapsiblePanel_Load(object sender, EventArgs e)
		{
			if (this._panelState == PanelStateOptions.Collapsed)
			{
				this.togglingImage.Image = Resources.CollapsedIcon;
			}
			else
			{
				this.togglingImage.Image = Resources.ExpandedIcon;
			}
		}

		private void CollapsiblePanel_SizeChanged(object sender, EventArgs e)
		{
			this.MoveNextPanel();
		}

		private void CollapsiblePanel_LocationChanged(object sender, EventArgs e)
		{
			this.MoveNextPanel();
		}

		private void ToggleState(object sender, EventArgs e)
		{
			this._panelState = ((this._panelState == PanelStateOptions.Collapsed) ? PanelStateOptions.Expanded : PanelStateOptions.Collapsed);
			this.UpdateState();
		}

		internal void UpdateState()
		{
			if (this._panelState == PanelStateOptions.Collapsed)
			{
				this.contentPanel.Visible = false;
				base.Height = this.titlePanel.Height;
				this.togglingImage.Image = Resources.CollapsedIcon;
			}
			else
			{
				int num = (this.contentPanel.Controls.Count != 1 || !this._autoHeight) ? this.contentPanel.Height : this.contentPanel.Controls[0].Height;
				base.Height = this.titlePanel.Height + num;
				this.contentPanel.Visible = true;
				this.togglingImage.Image = Resources.ExpandedIcon;
				Panel panel = base.Parent as Panel;
				while (panel != null && panel.AutoSize)
				{
					panel = (panel.Parent as Panel);
				}
				if (panel != null)
				{
					panel.ScrollControlIntoView(this);
				}
			}
		}

		private void MoveNextPanel()
		{
			if (this._nextPanel != null)
			{
				CollapsiblePanel nextPanel = this._nextPanel;
				Point location = base.Location;
				int x = location.X;
				location = base.Location;
				nextPanel.Location = new Point(x, location.Y + base.Size.Height);
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing && this.components != null)
			{
				this.components.Dispose();
			}
			base.Dispose(disposing);
		}

		private void InitializeComponent()
		{
			this.components = new Container();
			ComponentResourceManager componentResourceManager = new ComponentResourceManager(typeof(CollapsiblePanel));
			this.collapsiblePanelImageList = new ImageList(this.components);
			this.titlePanel = new Panel();
			this.titleTableLayoutPanel = new TableLayoutPanel();
			this.togglingImage = new PictureBox();
			this.lblPanelTitle = new Label();
			this.contentPanel = new ContentPanel();
			this.titlePanel.SuspendLayout();
			this.titleTableLayoutPanel.SuspendLayout();
			((ISupportInitialize)this.togglingImage).BeginInit();
			base.SuspendLayout();
			this.collapsiblePanelImageList.ImageStream = (ImageListStreamer)componentResourceManager.GetObject("collapsiblePanelImageList.ImageStream");
			this.collapsiblePanelImageList.TransparentColor = Color.Transparent;
			this.collapsiblePanelImageList.Images.SetKeyName(0, "ExpandIcon.jpg");
			this.titlePanel.BackColor = Color.DarkGray;
			this.titlePanel.BackgroundImage = Resources.titleBackground;
			this.titlePanel.BackgroundImageLayout = ImageLayout.Stretch;
			this.titlePanel.Controls.Add(this.titleTableLayoutPanel);
			this.titlePanel.Dock = DockStyle.Top;
			this.titlePanel.Location = new Point(0, 0);
			this.titlePanel.Name = "titlePanel";
			this.titlePanel.Size = new Size(150, 24);
			this.titlePanel.TabIndex = 0;
			this.titleTableLayoutPanel.BackColor = Color.Transparent;
			this.titleTableLayoutPanel.ColumnCount = 2;
			this.titleTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24f));
			this.titleTableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			this.titleTableLayoutPanel.Controls.Add(this.togglingImage, 0, 0);
			this.titleTableLayoutPanel.Controls.Add(this.lblPanelTitle, 1, 0);
			this.titleTableLayoutPanel.Dock = DockStyle.Fill;
			this.titleTableLayoutPanel.Location = new Point(0, 0);
			this.titleTableLayoutPanel.Name = "titleTableLayoutPanel";
			this.titleTableLayoutPanel.RowCount = 1;
			this.titleTableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			this.titleTableLayoutPanel.Size = new Size(150, 24);
			this.titleTableLayoutPanel.TabIndex = 2;
			this.titleTableLayoutPanel.Click += this.ToggleState;
			this.togglingImage.Anchor = AnchorStyles.None;
			this.togglingImage.BackColor = Color.Transparent;
			this.togglingImage.Image = Resources.ExpandedIcon;
			this.togglingImage.Location = new Point(7, 7);
			this.togglingImage.Name = "togglingImage";
			this.togglingImage.Size = new Size(10, 10);
			this.togglingImage.SizeMode = PictureBoxSizeMode.StretchImage;
			this.togglingImage.TabIndex = 0;
			this.togglingImage.TabStop = false;
			this.togglingImage.Click += this.ToggleState;
			this.lblPanelTitle.Anchor = AnchorStyles.Left;
			this.lblPanelTitle.AutoEllipsis = true;
			this.lblPanelTitle.AutoSize = true;
			this.lblPanelTitle.BackColor = Color.Transparent;
			this.lblPanelTitle.Font = new Font("Segoe UI Semibold", 9f, FontStyle.Regular, GraphicsUnit.Point, 0);
			this.lblPanelTitle.ForeColor = Color.WhiteSmoke;
			this.lblPanelTitle.Location = new Point(27, 4);
			this.lblPanelTitle.Name = "lblPanelTitle";
			this.lblPanelTitle.Size = new Size(59, 15);
			this.lblPanelTitle.TabIndex = 1;
			this.lblPanelTitle.Text = "Panel title";
			this.lblPanelTitle.Click += this.ToggleState;
			this.contentPanel.Location = new Point(0, 24);
			this.contentPanel.Margin = new Padding(2);
			this.contentPanel.Name = "contentPanel";
			this.contentPanel.Size = new Size(150, 126);
			this.contentPanel.TabIndex = 1;
			base.AutoScaleDimensions = new SizeF(96f, 96f);
			base.AutoScaleMode = AutoScaleMode.Dpi;
			base.Controls.Add(this.contentPanel);
			base.Controls.Add(this.titlePanel);
			base.Name = "CollapsiblePanel";
			this.titlePanel.ResumeLayout(false);
			this.titleTableLayoutPanel.ResumeLayout(false);
			this.titleTableLayoutPanel.PerformLayout();
			((ISupportInitialize)this.togglingImage).EndInit();
			base.ResumeLayout(false);
			base.PerformLayout();
		}

		protected override AccessibleObject CreateAccessibilityInstance()
		{
			return new CollapsiblePanelAccessibleObject(this);
		}

		/// <summary>
		/// 名称里带上展开状态，读屏一进来就能听出这一块现在是开的还是收起的。
		/// 名称取标题条文字（"信号源：RTL-SDR (USB)" 这类动态标题也能跟上）。
		/// </summary>
		private sealed class CollapsiblePanelAccessibleObject : Control.ControlAccessibleObject
		{
			private readonly CollapsiblePanel _owner;

			public CollapsiblePanelAccessibleObject(CollapsiblePanel owner) : base(owner)
			{
				this._owner = owner;
			}

			public override string Name
			{
				get
				{
					string panelTitle = this._owner.PanelTitle;
					string text = this._owner.IsCollapsed ? "已收起" : "已展开";
					if (string.IsNullOrEmpty(panelTitle))
					{
						return text;
					}
					return panelTitle + "，" + text;
				}
				set
				{
				}
			}

			// .NET Framework 的 AccessibleObject.Description 只有 getter，没有 setter，
			// 所以这里只能重写 get（写 set 会报 CS0546）。要改说明文字就改这个返回值。
			// 说明文字只在本次进程内第一次真正进入折叠面板时给出，之后一律返回空串，
			// 避免每切换一个面板就重复念一遍操作方式。名称里的"已展开/已收起"照常保留。
			public override string Description
			{
				get
				{
					if (!CollapsiblePanel._hintArmed)
					{
						return string.Empty;
					}
					if (CollapsiblePanel._hintGivenAt != DateTime.MinValue)
					{
						if ((DateTime.UtcNow - CollapsiblePanel._hintGivenAt).TotalMilliseconds > 600.0)
						{
							return string.Empty;
						}
					}
					else
					{
						CollapsiblePanel._hintGivenAt = DateTime.UtcNow;
					}
					return "左右光标展开或收起，回车或空格切换";
				}
			}

			public override AccessibleRole Role
			{
				get
				{
					return AccessibleRole.Grouping;
				}
			}

			// 这里不重写 State：MSAA 里 STATE_SYSTEM_COLLAPSED 与 STATE_SYSTEM_EXPANDED
			// 是同一个位（0x400），这一个位无法区分"展开"与"收起"，能区分的只有 Name 里的后缀。
			// 因此重写 State 只会带来编译风险（依赖 AccessibleStates.Collapsed/Expanded 成员），
			// 换不到任何额外信息，直接交给基类。
		}
	}
}
