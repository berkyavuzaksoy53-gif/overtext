namespace AnlikAltyazi;

/// <summary>Tıklayıp tuş kombinasyonuna basarak kısayol seçilen kutu.</summary>
public sealed class HotkeyBox : TextBox
{
    HotkeyDef value;
    public event Action<HotkeyDef>? Changed;

    public HotkeyBox(HotkeyDef initial, Palette p)
    {
        value = initial;
        ReadOnly = true;
        ShortcutsEnabled = false;
        Cursor = Cursors.Hand;
        BackColor = p.Input;
        ForeColor = p.Text;
        BorderStyle = BorderStyle.FixedSingle;
        Text = value.ToString();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;
        var key = e.KeyCode;
        int mods = (e.Control ? 2 : 0) | (e.Alt ? 1 : 0) | (e.Shift ? 4 : 0);

        if (key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LWin or Keys.RWin)
        {
            Text = HotkeyDef.ModsText(mods) + " + …";
            return;
        }
        if (mods == 0 && key is Keys.Back or Keys.Delete or Keys.Escape)
            value = new HotkeyDef();
        else
            value = new HotkeyDef { Mods = mods, Key = (int)key };

        Text = value.ToString();
        Changed?.Invoke(value);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        Text = value.ToString();
        base.OnKeyUp(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Alt/F10 gibi tuşların menüye gitmesini engelle; hepsi OnKeyDown'a gelsin
        const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
        if (Focused && (msg.Msg == WM_KEYDOWN || msg.Msg == WM_SYSKEYDOWN))
        {
            OnKeyDown(new KeyEventArgs(keyData));
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
