using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace TempDesk.Services.Hotkeys;

internal sealed class HotkeyService : IDisposable
{
    private const int Message = 0x0312;
    private const uint NoRepeat = 0x4000;
    private readonly HwndSource _source;
    private readonly Action _activate;
    private int _id;
    public string Current { get; private set; } = "";

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint handle, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint handle, int id);

    public HotkeyService(Window window, Action activate)
    {
        nint handle = new WindowInteropHelper(window).EnsureHandle();
        _source = HwndSource.FromHwnd(handle) ?? throw new InvalidOperationException("Окно недоступно.");
        _source.AddHook(Receive);
        _activate = activate;
    }

    public static string Describe(Key key, ModifierKeys modifiers)
    {
        if ((modifiers & (ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift)) == 0 ||
            modifiers.HasFlag(ModifierKeys.Windows) ||
            key is not (>= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or >= Key.F1 and <= Key.F24))
            throw new ArgumentException("Укажите Ctrl или Alt с буквой, цифрой либо функциональной клавишей.");
        if (modifiers == ModifierKeys.Control && key is Key.C or Key.V)
            throw new ArgumentException("Ctrl+C и Ctrl+V остаются доступными для обычного копирования и вставки.");
        if (modifiers == ModifierKeys.Shift && key is not (>= Key.F1 and <= Key.F24))
            throw new ArgumentException("Добавьте Ctrl или Alt, чтобы не мешать вводу текста.");
        return new KeyGestureConverter().ConvertToInvariantString(new KeyGesture(key, modifiers))!;
    }

    public void Set(string gesture)
    {
        if (gesture == Current) return;
        if (gesture.Length == 0)
        {
            Unregister();
            return;
        }
        KeyGesture parsed;
        try
        {
            parsed = (KeyGesture)new KeyGestureConverter().ConvertFromInvariantString(gesture)!;
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or FormatException)
        {
            throw new ArgumentException("Укажите другое сочетание клавиш.", ex);
        }
        string normalized = Describe(parsed.Key, parsed.Modifiers);
        if (normalized == Current) return;
        int newId = _id == 70 ? 71 : 70;
        if (!RegisterHotKey(_source.Handle, newId, NoRepeat | (uint)parsed.Modifiers,
            (uint)KeyInterop.VirtualKeyFromKey(parsed.Key)))
            throw new InvalidOperationException($"Не удалось зарегистрировать {normalized}. Сочетание может быть занято. Выберите другое в настройках поведения.");
        Unregister();
        _id = newId;
        Current = normalized;
    }

    private nint Receive(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == Message && _id != 0 && wParam == _id)
        {
            handled = true;
            _source.Dispatcher.InvokeAsync(_activate);
        }
        return 0;
    }

    private void Unregister()
    {
        if (_id != 0 && !_source.IsDisposed)
            UnregisterHotKey(_source.Handle, _id);
        _id = 0;
        Current = "";
    }

    public void Dispose()
    {
        Unregister();
        if (!_source.IsDisposed)
            _source.RemoveHook(Receive);
    }
}
