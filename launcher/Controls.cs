using System.Runtime.InteropServices;

namespace DiRT1VR;

// The VR shortcuts: a key with modifiers (Ctrl 1, Alt 2, Shift 4, as the renderer reads them), and
// a pad or wheel button for recentring (the device's name and the button 1..32).
internal sealed record Shortcut(int Key, int Mods)
{
    public static readonly Shortcut None = new(0, 0);

    public override string ToString()
    {
        if (Key == 0) return "(none)";
        var parts = new List<string>();
        if ((Mods & 1) != 0) parts.Add("Ctrl");
        if ((Mods & 2) != 0) parts.Add("Alt");
        if ((Mods & 4) != 0) parts.Add("Shift");
        parts.Add(KeyName(Key));
        return string.Join("+", parts);
    }

    public static string KeyName(int key) => (Keys)key switch
    {
        Keys.Delete => "Delete",
        Keys.Tab => "Tab",
        >= Keys.D0 and <= Keys.D9 => ((char)key).ToString(),
        >= Keys.NumPad0 and <= Keys.NumPad9 => "Numpad " + (key - (int)Keys.NumPad0),
        Keys.Next => "Page Down",
        Keys.Prior => "Page Up",
        Keys.Back => "Backspace",
        Keys.Return => "Enter",
        var other => other.ToString(),
    };
}

internal sealed record DeviceButton(string Device, int Button)
{
    public override string ToString() => $"{Device}, button {Button}";
    public string Environment => $"{Device}|{Button}";
}

// The winmm joystick API (DirectInput wheels and pads): which buttons are down, per device.
internal static class Joysticks
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct JoyCaps
    {
        public ushort Mid, Pid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public uint XMin, XMax, YMin, YMax, ZMin, ZMax, NumButtons, PeriodMin, PeriodMax, RMin, RMax, UMin, UMax, VMin, VMax, Caps, MaxAxes, NumAxes, MaxButtons;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string RegKey;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string OemVxd;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JoyInfoEx
    {
        public uint Size, Flags, X, Y, Z, R, U, V, Buttons, ButtonNumber, Pov, Reserved1, Reserved2;
    }

    [DllImport("winmm.dll")] private static extern uint joyGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern uint joyGetDevCapsW(UIntPtr id, ref JoyCaps caps, uint size);
    [DllImport("winmm.dll")] private static extern uint joyGetPosEx(uint id, ref JoyInfoEx info);

    private const uint ReturnButtons = 0x80;

    // (name, buttons) of each connected device.
    public static List<(string Name, uint Buttons)> Read()
    {
        var devices = new List<(string, uint)>();
        var count = Math.Min(joyGetNumDevs(), 16u);
        for (uint id = 0; id < count; ++id)
        {
            var info = new JoyInfoEx { Size = (uint)Marshal.SizeOf<JoyInfoEx>(), Flags = ReturnButtons };
            if (joyGetPosEx(id, ref info) != 0) continue;
            var caps = new JoyCaps();
            if (joyGetDevCapsW(id, ref caps, (uint)Marshal.SizeOf<JoyCaps>()) != 0) continue;
            devices.Add((caps.Name, info.Buttons));
        }
        return devices;
    }

    // The first button pressed (not held at the start) within the time, or null.
    public static async Task<DeviceButton?> Capture(TimeSpan time, CancellationToken cancellation)
    {
        var start = Read().ToDictionary(d => d.Name, d => d.Buttons);
        var end = DateTime.UtcNow + time;
        while (DateTime.UtcNow < end)
        {
            await Task.Delay(40, cancellation);
            foreach (var (name, buttons) in Read())
            {
                var before = start.TryGetValue(name, out var held) ? held : 0u;
                var pressed = buttons & ~before;
                if (pressed != 0) return new DeviceButton(name, System.Numerics.BitOperations.TrailingZeroCount(pressed) + 1);
                start[name] = buttons & before; // a held button released counts when pressed again
            }
        }
        return null;
    }
}

// A button that shows a shortcut and, clicked, takes the next key pressed (with Ctrl, Alt, Shift
// unless modifiers are not allowed). Esc cancels, Backspace sets none.
internal sealed class ShortcutBox : Button
{
    private Shortcut value = Shortcut.None;
    private bool capturing;

    public ShortcutBox(bool modifiers)
    {
        Modifiers = modifiers;
        AutoSize = true;
        MinimumSize = new Size(160, 0);
        Click += (_, _) => { capturing = true; Text = "Press a key… (Esc cancels, Backspace: none)"; };
        LostFocus += (_, _) => Stop();
        PreviewKeyDown += (_, e) => { if (capturing) e.IsInputKey = true; };
        KeyDown += (_, e) =>
        {
            if (!capturing) return;
            e.Handled = e.SuppressKeyPress = true;
            var key = e.KeyCode;
            if (key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LControlKey or Keys.RControlKey or Keys.LShiftKey or Keys.RShiftKey or Keys.LMenu or Keys.RMenu)
                return;
            if (key == Keys.Escape) { Stop(); return; }
            Value = key == Keys.Back ? Shortcut.None
                : new Shortcut((int)key, Modifiers ? (e.Control ? 1 : 0) | (e.Alt ? 2 : 0) | (e.Shift ? 4 : 0) : 0);
            Stop();
            Changed?.Invoke(this, EventArgs.Empty);
        };
        Text = value.ToString();
    }

    public bool Modifiers { get; }
    public event EventHandler? Changed;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Shortcut Value
    {
        get => value;
        set { this.value = value; Text = value.ToString(); }
    }

    private void Stop()
    {
        capturing = false;
        Text = value.ToString();
    }
}
