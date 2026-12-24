using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using TempDesk.Services.Settings;

namespace TempDesk.Helpers;

public class DialogWindow : Window
{
    protected virtual bool InProgress => false;

    public DialogWindow()
    {
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        MaxHeight = SystemParameters.WorkArea.Height - 16;
        MaxWidth = SystemParameters.WorkArea.Width - 16;
        CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => Close()));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.UpdateFrame(this);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !e.Handled)
        {
            e.Handled = true;
            Close();
        }
        base.OnKeyDown(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (InProgress) e.Cancel = true;
        base.OnClosing(e);
    }
}
