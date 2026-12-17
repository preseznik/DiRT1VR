using System.Drawing;
using System.Windows.Forms;
namespace DiRT1VR;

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
