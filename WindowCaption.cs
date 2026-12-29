using System.Runtime.InteropServices;

namespace Pulse;

internal static class WindowCaption
{
    const int DarkMode = 20, CaptionColor = 35, TextColor = 36;
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint hwnd, int attribute, in int value, int size);

    internal static bool Apply(nint hwnd, string theme)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10,0,17763)) return false;
        bool contrast = SystemInformation.HighContrast;
        int Set(int attribute, int value) => DwmSetWindowAttribute(hwnd, attribute, value, sizeof(int));
        Set(OperatingSystem.IsWindowsVersionAtLeast(10,0,18985) ? DarkMode : 19,
            !contrast && theme != "light" ? 1 : 0);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)) return false;

        var (background, text) = Colors(theme);
        int ColorRef(int rgb) => contrast ? -1 : ColorTranslator.ToWin32(Color.FromArgb(rgb));
        var captionResult = Set(CaptionColor, ColorRef(background));
        var textResult = Set(TextColor, ColorRef(text));
        return captionResult >= 0 && textResult >= 0;
    }

    // Match --header and --text in ui/style.css. DWM takes COLORREF, not RGB.
    internal static (int background, int text) Colors(string theme) => theme switch
        {
            "oled" => (0, 0xeeeeef),
            "light" => (0xffffff, 0x191d2c),
            "ocean" => (0x0b1c2e, 0xf0f8ff),
            "ice" => (0x17243d, 0xf1faff),
            "pine" => (0x11231f, 0xeffff8),
            "rose" => (0x2b1923, 0xfff3f8),
            "amber" => (0x251f16, 0xfff9ea),
            "sunset" => (0x301c25, 0xfff6ea),
            "aurora" => (0x0a222c, 0xf0fffb),
            "pixel" => (0x1d1641, 0xfff9e7),
            "plum" => (0x211928, 0xfbf4ff),
            _ => (0x15161b, 0xf6f6fa)
        };
}

// Windows 10 has no per-window DWM caption color. Keep the resizable
// system frame and reclaim just the title area for a docked client strip.
internal class CaptionForm : Form
{
    readonly CaptionStrip? strip;

    internal CaptionForm(bool? custom = null)
    {
        if (custom ?? !OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))
        {
            strip = new CaptionStrip(this);
            Controls.Add(strip);
        }
    }

    internal void ApplyCaption(string theme)
    {
        if (strip == null) WindowCaption.Apply(Handle,theme);
        else strip.Apply(theme);
    }

    protected override void WndProc(ref Message m)
    {
        const int CalculateClient = 0x83, HitTest = 0x84;
        if (strip != null && m.Msg == CalculateClient && m.LParam != 0)
        {
            int left = Marshal.ReadInt32(m.LParam);
            int top = Marshal.ReadInt32(m.LParam,4);
            base.WndProc(ref m);
            // The first RECT is the new client area in both forms of WM_NCCALCSIZE.
            int border = Math.Max(0,Marshal.ReadInt32(m.LParam)-left);
            Marshal.WriteInt32(m.LParam,4,top+(WindowState == FormWindowState.Maximized ? border : 0));
            m.Result = 0;
            return;
        }
        if (strip != null && m.Msg == HitTest)
        {
            var p = PointToClient(new Point(unchecked((int)m.LParam)));
            if (strip.Bounds.Contains(p))
            {
                if (WindowState == FormWindowState.Normal && p.Y < LogicalToDeviceUnits(5))
                {
                    m.Result = 12; // HTTOP
                    return;
                }
                m.Result = p.X < strip.Height ? 3 : 2; // HTSYSMENU / HTCAPTION
                return;
            }
        }
        base.WndProc(ref m);
    }

    sealed class CaptionStrip : Panel
    {
        readonly Form owner;
        readonly Button minimize, maximize, close;
        internal CaptionStrip(Form form)
        {
            owner = form;
            Dock = DockStyle.Top;
            DoubleBuffered = true;
            minimize = Add("Свернуть","\uE921",()=>owner.WindowState = FormWindowState.Minimized);
            maximize = Add("Развернуть","\uE922",()=>owner.WindowState =
                owner.WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized);
            close = Add("Закрыть","\uE8BB",owner.Close);
            owner.TextChanged += (_,_)=>Invalidate();
            owner.Resize += (_,_)=>Arrange();
            SizeChanged += (_,_)=>Arrange();
            DpiChangedAfterParent += (_,_)=>Arrange();
            Arrange();
        }

        Button Add(string name,string glyph,Action action)
        {
            var button = new Button
            {
                AccessibleName = name, Text = glyph, FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe MDL2 Assets", 9), TabStop = false,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (_,_)=>action();
            Controls.Add(button);
            return button;
        }

        void Arrange()
        {
            Height = LogicalToDeviceUnits(32);
            int width = LogicalToDeviceUnits(46);
            close.SetBounds(Width-width,0,width,Height);
            maximize.SetBounds(Width-width*2,0,width,Height);
            minimize.SetBounds(Width-width*3,0,width,Height);
            bool full = owner.WindowState == FormWindowState.Maximized;
            maximize.Text = full ? "\uE923" : "\uE922";
            maximize.AccessibleName = full ? "Восстановить" : "Развернуть";
            Invalidate();
        }

        internal void Apply(string theme)
        {
            var (bg,fg) = WindowCaption.Colors(theme);
            BackColor = SystemInformation.HighContrast ? SystemColors.ActiveCaption : Color.FromArgb(bg | unchecked((int)0xff000000));
            ForeColor = SystemInformation.HighContrast ? SystemColors.ActiveCaptionText : Color.FromArgb(fg | unchecked((int)0xff000000));
            foreach (Button button in Controls)
            {
                button.BackColor = BackColor;
                button.ForeColor = ForeColor;
                button.FlatAppearance.MouseOverBackColor = button == close ? Color.IndianRed :
                    theme == "light" ? ControlPaint.Dark(BackColor,.05f) : ControlPaint.Light(BackColor,.12f);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int size = LogicalToDeviceUnits(16), pad = (Height-size)/2;
            if (owner.Icon != null) e.Graphics.DrawIcon(owner.Icon,new Rectangle(pad,pad,size,size));
            TextRenderer.DrawText(e.Graphics,owner.Text,Font,new Rectangle(Height,0,Math.Max(0,minimize.Left-Height),Height),
                ForeColor,TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84) { m.Result = -1; return; } // pass drag/double-click to the form
            base.WndProc(ref m);
        }
    }
}
