namespace Pulse;

// The dashboard owns the polling task. Hiding only the window keeps the
// driver session, verified overrides and fan protection alive.
internal sealed class TuningTray : IDisposable
{
    readonly Form window;
    readonly ContextMenuStrip menu = new();
    readonly NotifyIcon icon;
    readonly Func<bool> pending;
    bool active, quitting, notified;
    internal bool Visible => icon.Visible;

    internal TuningTray(Form window, Func<bool> pending)
    {
        this.window = window;
        this.pending = pending;
        menu.Items.Add("Открыть Pulse", null, (_, _) => Restore());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Сбросить настройки сеанса и выйти", null, (_, _) => Exit());
        icon = new NotifyIcon
        {
            Icon = window.Icon ?? SystemIcons.Application,
            ContextMenuStrip = menu,
            Text = "Pulse"
        };
        icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Restore(); };
        icon.BalloonTipClicked += (_, _) => Restore();
    }

    internal void Update(TuningState state)
    {
        active = state.Active;
        icon.Text = active ? "Pulse · Настройки активны" : "Pulse · Мониторинг";
        icon.Visible = active || !window.Visible;
        if (!window.Visible && (!state.success || !active))
        {
            Restore();
            icon.Visible = active;
        }
    }

    internal bool HideOnClose(CloseReason reason)
    {
        if (reason != CloseReason.UserClosing || quitting || (!active && !pending())) return false;
        icon.Visible = true;
        window.Hide();
        if (!notified)
        {
            notified = true;
            icon.ShowBalloonTip(5000, "Pulse работает в фоне",
                "Настройки остаются в силе. Нажмите значок для возврата или откройте его меню для выхода.",
                ToolTipIcon.Info);
        }
        return true;
    }

    internal void Restore()
    {
        if (quitting) return;
        window.Show();
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        window.Activate();
        icon.Visible = active || pending();
    }

    internal void Exit()
    {
        if (quitting) return;
        quitting = true;
        window.Close();
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
    }
}
