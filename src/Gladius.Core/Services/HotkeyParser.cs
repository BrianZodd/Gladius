namespace Gladius.Core.Services;

public sealed record ParsedHotkey(string Canonical, uint Modifiers, uint VirtualKey);

public static class HotkeyParser
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const uint ModNoRepeat = 0x4000;

    private static readonly Dictionary<string, (uint Bit, string Display, int Order)> ModifierMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["ctrl"] = (ModControl, "Ctrl", 0),
            ["control"] = (ModControl, "Ctrl", 0),
            ["alt"] = (ModAlt, "Alt", 1),
            ["shift"] = (ModShift, "Shift", 2),
            ["win"] = (ModWin, "Win", 3),
            ["super"] = (ModWin, "Win", 3),
            ["meta"] = (ModWin, "Win", 3)
        };

    public static ParsedHotkey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        string trimmed = text.Trim();
        if (string.Equals(trimmed, AppInfo.HotkeyOff, StringComparison.OrdinalIgnoreCase))
            return null;

        string[] parts = trimmed.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return null;

        uint mods = 0;
        SortedDictionary<int, string> orderedMods = new();
        uint vk = 0;
        string? keyDisplay = null;

        foreach (string part in parts)
        {
            if (ModifierMap.TryGetValue(part, out var mod))
            {
                mods |= mod.Bit;
                orderedMods[mod.Order] = mod.Display;
                continue;
            }

            if (keyDisplay is not null)
                return null; // More than one primary key is invalid.

            if (!TryParseKey(part, out vk, out keyDisplay))
                return null;
        }

        if (keyDisplay is null || vk == 0)
            return null;

        // Letters, digits, and Space require Ctrl, Alt, or Win so normal typing is never stolen.
        bool isFunctionKey = vk is >= 0x70 and <= 0x87;
        bool hasPrimaryMod = (mods & (ModControl | ModAlt | ModWin)) != 0;
        if (!isFunctionKey && !hasPrimaryMod)
            return null;

        string canonical = orderedMods.Count > 0
            ? $"{string.Join("+", orderedMods.Values)}+{keyDisplay}"
            : keyDisplay;

        return new ParsedHotkey(canonical, mods | ModNoRepeat, vk);
    }

    public static bool IsOff(string? text) =>
        string.IsNullOrWhiteSpace(text) ||
        string.Equals(text.Trim(), AppInfo.HotkeyOff, StringComparison.OrdinalIgnoreCase);

    private static bool TryParseKey(string token, out uint vk, out string display)
    {
        vk = 0;
        display = string.Empty;

        if (token.Length == 1)
        {
            char c = char.ToUpperInvariant(token[0]);
            if (c is >= 'A' and <= 'Z')
            {
                vk = c;
                display = c.ToString();
                return true;
            }
            if (c is >= '0' and <= '9')
            {
                vk = c;
                display = c.ToString();
                return true;
            }
            return false;
        }

        if (string.Equals(token, "Space", StringComparison.OrdinalIgnoreCase))
        {
            vk = 0x20;
            display = "Space";
            return true;
        }

        if ((token[0] == 'F' || token[0] == 'f') && int.TryParse(token[1..], out int fn) && fn is >= 1 and <= 24)
        {
            vk = (uint)(0x6F + fn);
            display = $"F{fn}";
            return true;
        }

        return false;
    }
}
