using System.Windows;
using TempDesk.Helpers;
using TempDesk.Services.Storage;

namespace TempDesk.Views;

public enum Choice { Cancel, Accept, Alternate }

public partial class PromptWindow : DialogWindow
{
    private Choice _choice;

    private PromptWindow(Window owner, string title, string message, string action)
    {
        InitializeComponent();
        Owner = owner;
        Title = title;
        Message.Text = message;
        Accept.Content = action;
    }

    public static Choice Ask(Window owner, string title, string message, string action,
        string? alternate = null, bool notice = false)
    {
        var dialog = new PromptWindow(owner, title, message, action);
        if (alternate is not null)
        {
            dialog.Alternate.Content = alternate;
            dialog.Alternate.Visibility = Visibility.Visible;
        }
        if (notice)
        {
            dialog.Cancel.Visibility = Visibility.Collapsed;
            dialog.Accept.IsDefault = true;
        }
        dialog.ShowDialog();
        return dialog._choice;
    }

    public static string? Rename(Window owner, string original)
    {
        var dialog = new PromptWindow(owner, L.Get("Rename"), L.Get("FileName"), L.Get("Save"));
        dialog.Input.Visibility = Visibility.Visible;
        dialog.Input.Text = original;
        dialog.Accept.IsDefault = true;
        dialog.Loaded += (_, _) =>
        {
            dialog.Input.Focus();
            dialog.Input.Select(0, Math.Max(1, Path.GetFileNameWithoutExtension(original).Length));
        };
        return dialog.ShowDialog() == true ? dialog.Input.Text : null;
    }

    private void AcceptClick(object sender, RoutedEventArgs e)
    {
        if (Input.IsVisible)
        {
            try { FileNames.Validate(Input.Text); }
            catch (Exception ex) when (ex is ArgumentException or IOException)
            {
                Problem.Text = ex.Message;
                Problem.Visibility = Visibility.Visible;
                return;
            }
        }
        _choice = Choice.Accept;
        DialogResult = true;
    }

    private void AlternateClick(object sender, RoutedEventArgs e)
    {
        _choice = Choice.Alternate;
        DialogResult = true;
    }
}
