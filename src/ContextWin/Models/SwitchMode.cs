namespace ContextWin.Models;

/// <summary>Which window list the switcher shows.</summary>
public enum SwitchMode
{
    /// <summary>Mode A: every top-level window on the current virtual desktop.</summary>
    AllWindows = 1,

    /// <summary>Mode B: only windows that belong to the currently active program.</summary>
    SameApp = 2,
}
