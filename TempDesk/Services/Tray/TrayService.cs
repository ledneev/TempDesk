using System.Drawing;
using L = TempDesk.Helpers.L;
using TempDesk.Services.Settings;
using Forms = System.Windows.Forms;

namespace TempDesk.Services.Tray;

internal sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Icon _graphic;
    private bool _explained;

    public TrayService(MainWindow window)
    {
        using var stream = System.Windows.Application.GetResourceStream(
            new Uri("/TempDesk;component/Resources/Icons/TempDesk.ico", UriKind.Relative)).Stream;
        _graphic = new Icon(stream, new Size(32, 32));
        _menu = new Forms.ContextMenuStrip
        {
            ShowImageMargin = false, ShowCheckMargin = false, Font = new Font("Segoe UI", 10),
            Padding = new Forms.Padding(4), RenderMode = Forms.ToolStripRenderMode.System
        };

        void Dispatch(Action action) => window.Dispatcher.InvokeAsync(action);
        void Add(string key, Action action)
        {
            var item = _menu.Items.Add(L.Get(key), null, (_, _) => Dispatch(action));
            item.Padding = new Forms.Padding(10, 5, 10, 5);
        }
        void ShowAnd(Action action)
        {
            window.BringToFront();
            if (window.Model.Ready) action();
        }

        Add("OpenApp", window.BringToFront);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        Add("NewFile", () => ShowAnd(() => window.Model.NewCommand.Execute(null)));
        Add("CreateFromClipboard", () => ShowAnd(() => window.Model.PasteCommand.Execute(null)));
        Add("ClearFiles", () => ShowAnd(() => window.Model.ClearCommand.Execute(null)));
        Add("Settings", () => ShowAnd(() => window.Model.PreferencesCommand.Execute(null)));
        _menu.Items.Add(new Forms.ToolStripSeparator());
        Add("Exit", () =>
        {
            if (window.Model.Busy) window.BringToFront();
            else _ = window.ExitAsync();
        });
        _menu.Opening += (_, _) =>
        {
            _menu.Items[4].Enabled = window.Model.CanClean;
            _menu.BackColor = ThemeService.IsDark ? Color.FromArgb(36, 40, 49) : Color.White;
            _menu.ForeColor = ThemeService.IsDark ? Color.WhiteSmoke : Color.FromArgb(25, 35, 53);
        };

        _icon = new Forms.NotifyIcon
        {
            Icon = _graphic, Text = "TempDesk", ContextMenuStrip = _menu, Visible = true
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) Dispatch(window.BringToFront);
        };
        window.HiddenToTray += ExplainOnce;
    }

    private void ExplainOnce()
    {
        if (_explained) return;
        _explained = true;
        _icon.ShowBalloonTip(2500, "TempDesk", "Приложение работает в трее. Файлы остаются на месте до выхода.",
            Forms.ToolTipIcon.Info);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        _graphic.Dispose();
    }
}
