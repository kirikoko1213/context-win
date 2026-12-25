using System.Text;

namespace ContextWin.Models;

/// <summary>
/// A global hotkey combination: Win32 modifier flags (MOD_*) plus a virtual-key code.
/// Immutable value type; formatting and parsing round-trip (e.g. "Ctrl+Shift+Q").
/// </summary>
public readonly record struct HotkeyGesture(uint Modifiers, uint VirtualKey)
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;

    public static HotkeyGesture DefaultAllWindows => new(ModControl, 0x51);              // Ctrl+Q
    public static HotkeyGesture DefaultSameApp => new(ModControl | ModShift, 0x51);     // Ctrl+Shift+Q

    public bool HasModifier(uint modifier) => (Modifiers & modifier) != 0;

    public bool IsValid => Modifiers != 0 && (Modifiers & ~(ModAlt | ModControl | ModShift | ModWin)) == 0 && IsSupportedKey(VirtualKey);

    public string Display
    {
        get
        {
            var sb = new StringBuilder();
            if (HasModifier(ModControl)) sb.Append("Ctrl+");
            if (HasModifier(ModShift)) sb.Append("Shift+");
            if (HasModifier(ModAlt)) sb.Append("Alt+");
            if (HasModifier(ModWin)) sb.Append("Win+");
            sb.Append(KeyName(VirtualKey));
            return sb.ToString();
        }
    }

    // ── Key tables ──────────────────────────────────────────────────────────────

    private static readonly Dictionary<string, uint> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Tab"] = 0x09,
        ["Enter"] = 0x0D,
        ["Return"] = 0x0D,
        ["Esc"] = 0x1B,
        ["Escape"] = 0x1B,
        ["Space"] = 0x20,
        ["Backspace"] = 0x08,
        ["Back"] = 0x08,
        ["Insert"] = 0x2D,
        ["Ins"] = 0x2D,
        ["Delete"] = 0x2E,
        ["Del"] = 0x2E,
        ["Home"] = 0x24,
        ["End"] = 0x23,
        ["PageUp"] = 0x21,
        ["PgUp"] = 0x21,
        ["PageDown"] = 0x22,
        ["PgDn"] = 0x22,
        ["Up"] = 0x26,
        ["Down"] = 0x28,
        ["Left"] = 0x25,
        ["Right"] = 0x27,
        ["PrintScreen"] = 0x2C,
        ["PrtSc"] = 0x2C,
        ["Pause"] = 0x13,
        ["ScrollLock"] = 0x91,
        ["CapsLock"] = 0x14,
        ["NumLock"] = 0x90,
        ["NumMul"] = 0x6A,
        ["NumAdd"] = 0x6B,
        ["NumSub"] = 0x6D,
        ["NumDec"] = 0x6E,
        ["NumDiv"] = 0x6F,
        ["`"] = 0xC0,
        ["OemTilde"] = 0xC0,
        ["-"] = 0xBD,
        ["OemMinus"] = 0xBD,
        ["="] = 0xBB,
        ["OemPlus"] = 0xBB,
        ["["] = 0xDB,
        ["OemOpenBrackets"] = 0xDB,
        ["]"] = 0xDD,
        ["OemCloseBrackets"] = 0xDD,
        ["\\"] = 0xDC,
        ["OemPipe"] = 0xDC,
        [";"] = 0xBA,
        ["OemSemicolon"] = 0xBA,
        ["'"] = 0xDE,
        ["OemQuotes"] = 0xDE,
        [","] = 0xBC,
        ["OemComma"] = 0xBC,
        ["."] = 0xBE,
        ["OemPeriod"] = 0xBE,
        ["/"] = 0xBF,
        ["OemQuestion"] = 0xBF,
    };

    private static readonly Dictionary<uint, string> VkToName = BuildVkToName();

    private static Dictionary<uint, string> BuildVkToName()
    {
        var map = new Dictionary<uint, string>();
        for (uint vk = 0x41; vk <= 0x5A; vk++) map[vk] = ((char)vk).ToString();
        for (uint vk = 0x30; vk <= 0x39; vk++) map[vk] = ((char)vk).ToString();
        for (uint vk = 0x70; vk <= 0x87; vk++) map[vk] = "F" + (vk - 0x70 + 1);
        for (uint i = 0; i <= 9; i++) map[0x60 + i] = "Num" + i;
        map[0x09] = "Tab";
        map[0x0D] = "Enter";
        map[0x1B] = "Esc";
        map[0x20] = "Space";
        map[0x08] = "Backspace";
        map[0x2D] = "Insert";
        map[0x2E] = "Delete";
        map[0x24] = "Home";
        map[0x23] = "End";
        map[0x21] = "PageUp";
        map[0x22] = "PageDown";
        map[0x26] = "Up";
        map[0x28] = "Down";
        map[0x25] = "Left";
        map[0x27] = "Right";
        map[0x2C] = "PrintScreen";
        map[0x13] = "Pause";
        map[0x91] = "ScrollLock";
        map[0x14] = "CapsLock";
        map[0x90] = "NumLock";
        map[0x6A] = "NumMul";
        map[0x6B] = "NumAdd";
        map[0x6D] = "NumSub";
        map[0x6E] = "NumDec";
        map[0x6F] = "NumDiv";
        map[0xC0] = "`";
        map[0xBD] = "-";
        map[0xBB] = "=";
        map[0xDB] = "[";
        map[0xDD] = "]";
        map[0xDC] = "\\";
        map[0xBA] = ";";
        map[0xDE] = "'";
        map[0xBC] = ",";
        map[0xBE] = ".";
        map[0xBF] = "/";
        return map;
    }

    public static string KeyName(uint vk) => VkToName.TryGetValue(vk, out var name) ? name : $"VK{vk:X2}";

    public static bool IsSupportedKey(uint vk) => VkToName.ContainsKey(vk);

    // ── Parsing / formatting ────────────────────────────────────────────────────

    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        string[] tokens = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length < 2) return false;

        uint mods = 0;
        for (int i = 0; i < tokens.Length - 1; i++)
        {
            switch (tokens[i].ToLowerInvariant())
            {
                case "ctrl":
                case "control":
                    mods |= ModControl;
                    break;
                case "shift":
                    mods |= ModShift;
                    break;
                case "alt":
                    mods |= ModAlt;
                    break;
                case "win":
                case "windows":
                case "logo":
                    mods |= ModWin;
                    break;
                default:
                    return false;
            }
        }

        if (mods == 0) return false;
        if (!TryParseKey(tokens[^1], out uint vk)) return false;
        if (!IsSupportedKey(vk)) return false;

        gesture = new HotkeyGesture(mods, vk);
        return true;
    }

    public static HotkeyGesture? Parse(string? text) => TryParse(text, out var g) ? g : null;

    private static bool TryParseKey(string token, out uint vk)
    {
        vk = 0;
        token = token.Trim();
        if (token.Length == 0) return false;

        if (token.Length == 1)
        {
            char c = char.ToUpperInvariant(token[0]);
            if (c >= 'A' && c <= 'Z') { vk = c; return true; }
            if (c >= '0' && c <= '9') { vk = (uint)c; return true; }
            if (NamedKeys.TryGetValue(token, out vk)) return true;
            if (NamedKeys.TryGetValue(token.ToUpperInvariant(), out vk)) return true;
            return false;
        }

        if (token[0] is 'F' or 'f' && int.TryParse(token.AsSpan(1), out int f) && f >= 1 && f <= 24)
        {
            vk = (uint)(0x70 + f - 1);
            return true;
        }

        if (token.StartsWith("Num", StringComparison.OrdinalIgnoreCase) && token.Length == 4 && char.IsDigit(token[3]))
        {
            vk = (uint)(0x60 + (token[3] - '0'));
            return true;
        }

        return NamedKeys.TryGetValue(token, out vk);
    }

    public override string ToString() => Display;
}
