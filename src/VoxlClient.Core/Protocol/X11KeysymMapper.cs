using System.Text;

namespace VoxlClient.Core.Protocol;

/// <summary>
/// Maps logical/physical key names and Unicode code points to X11 KeySyms expected by Voxl.
/// </summary>
public static class X11KeysymMapper
{
    public const uint XK_BackSpace = 0xff08;
    public const uint XK_Tab = 0xff09;
    public const uint XK_Return = 0xff0d;
    public const uint XK_Pause = 0xff13;
    public const uint XK_Scroll_Lock = 0xff14;
    public const uint XK_Escape = 0xff1b;
    public const uint XK_Delete = 0xffff;
    public const uint XK_Home = 0xff50;
    public const uint XK_Left = 0xff51;
    public const uint XK_Up = 0xff52;
    public const uint XK_Right = 0xff53;
    public const uint XK_Down = 0xff54;
    public const uint XK_Page_Up = 0xff55;
    public const uint XK_Page_Down = 0xff56;
    public const uint XK_End = 0xff57;
    public const uint XK_Print = 0xff61;
    public const uint XK_Insert = 0xff63;
    public const uint XK_Menu = 0xff67;
    public const uint XK_Num_Lock = 0xff7f;
    public const uint XK_Shift_L = 0xffe1;
    public const uint XK_Shift_R = 0xffe2;
    public const uint XK_Control_L = 0xffe3;
    public const uint XK_Control_R = 0xffe4;
    public const uint XK_Caps_Lock = 0xffe5;
    public const uint XK_Alt_L = 0xffe9;
    public const uint XK_Alt_R = 0xffea;
    public const uint XK_Super_L = 0xffeb;
    public const uint XK_Super_R = 0xffec;
    public const uint XK_ISO_Level3_Shift = 0xfe03;

    public static string NormalizePhysicalKey(string key, string logicalKey)
    {
        // Some desktop backends supply only the logical DOM key.
        if (key == "Unknown")
        {
            if (logicalKey.Length == 1 && char.IsAsciiDigit(logicalKey[0])) return "D" + logicalKey;
            key = logicalKey switch
            {
                "Shift" => "ShiftLeft", "Control" => "ControlLeft", "Alt" => "AltLeft",
                "Meta" => "MetaLeft", " " => "Space",
                _ => logicalKey.Length == 1 ? logicalKey.ToUpperInvariant() : logicalKey
            };
        }
        return key switch
        {
            "ShiftLeft" => "LeftShift", "ShiftRight" => "RightShift",
            "ControlLeft" => "LeftCtrl", "ControlRight" => "RightCtrl",
            "AltLeft" => "LeftAlt", "AltRight" => "RightAlt",
            "MetaLeft" => "LeftMeta", "MetaRight" => "RightMeta",
            "Backspace" => "Back", "ContextMenu" => "Apps", "NumpadEnter" => "Enter",
            "Backquote" => "OemTilde", "Equal" => "OemPlus", "Minus" => "OemMinus",
            "BracketLeft" => "OemOpenBrackets", "BracketRight" => "OemCloseBrackets",
            "Backslash" => "OemPipe", "Quote" => "OemQuotes", "Slash" => "OemQuestion",
            "Comma" or "Period" or "Semicolon" => "Oem" + key,
            _ when key.StartsWith("Key") => key[3..],
            _ when key.StartsWith("Digit") => "D" + key[5..],
            _ when key.StartsWith("Arrow") => key[5..],
            _ when key.StartsWith("Numpad") => key.Length == 7 ? "NumPad" + key[6..] : key[6..],
            _ => key
        };
    }

    public static uint FromCodePoint(int codePoint)
    {
        if (codePoint == '\n' || codePoint == '\r')
            return XK_Return;
        if (codePoint == '\t')
            return XK_Tab;
        if ((codePoint >= 0x20 && codePoint <= 0x7e) || (codePoint >= 0xa0 && codePoint <= 0xff))
            return (uint)codePoint;
        if (codePoint > 0)
            return 0x01000000u + (uint)codePoint;
        return 0;
    }

    public static IEnumerable<uint> EnumerateTextKeysyms(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            var ks = FromCodePoint(rune.Value);
            if (ks != 0)
                yield return ks;
        }
    }

    /// <summary>
    /// Resolves modifier keysym with platform-aware Command/Control mapping, matching tembo/voxl web client:
    /// - macOS viewer -> Linux desktop: Command maps to Control so Cmd+C/V/W work naturally on Linux.
    /// - Non-macOS viewer -> macOS desktop: Control maps to Super (Command).
    /// </summary>
    public static uint MapModifier(string keyName, bool localIsMac, bool remoteIsMac)
    {
        return keyName switch
        {
            "LeftShift" => XK_Shift_L,
            "RightShift" => XK_Shift_R,
            "LeftAlt" => XK_Alt_L,
            "RightAlt" => XK_Alt_R,
            "LeftCtrl" => MapCtrlOrMeta(isCtrl: true, isRight: false, localIsMac, remoteIsMac),
            "RightCtrl" => MapCtrlOrMeta(isCtrl: true, isRight: true, localIsMac, remoteIsMac),
            "LWin" or "LeftMeta" => MapCtrlOrMeta(isCtrl: false, isRight: false, localIsMac, remoteIsMac),
            "RWin" or "RightMeta" => MapCtrlOrMeta(isCtrl: false, isRight: true, localIsMac, remoteIsMac),
            _ => 0
        };
    }

    private static uint MapCtrlOrMeta(bool isCtrl, bool isRight, bool localIsMac, bool remoteIsMac)
    {
        var ctrl = isRight ? XK_Control_R : XK_Control_L;
        var sup = isRight ? XK_Super_R : XK_Super_L;

        if (remoteIsMac)
            return localIsMac == isCtrl ? ctrl : sup;

        if (localIsMac && !isCtrl)
            return ctrl;

        return isCtrl ? ctrl : sup;
    }

    /// <summary>
    /// Maps a normalized key name + shift state to an X11 KeySym.
    /// </summary>
    public static uint FromKeyName(string keyName, bool shift, bool localIsMac, bool remoteIsMac)
    {
        var mod = MapModifier(keyName, localIsMac, remoteIsMac);
        if (mod != 0)
            return mod;

        // F1..F24
        if (keyName.Length is 2 or 3 && keyName[0] == 'F' && int.TryParse(keyName.AsSpan(1), out var fn) && fn is >= 1 and <= 24)
            return (uint)(0xffbd + fn);

        // Single letter A..Z
        if (keyName.Length == 1 && keyName[0] is >= 'A' and <= 'Z')
            return shift ? (uint)keyName[0] : (uint)(keyName[0] + 32);

        // Top-row digits D0..D9
        if (keyName.Length == 2 && keyName[0] == 'D' && keyName[1] is >= '0' and <= '9')
        {
            const string shiftedDigits = ")!@#$%^&*(";
            var digit = keyName[1] - '0';
            return shift ? (uint)shiftedDigits[digit] : (uint)keyName[1];
        }

        // Numpad 0..9
        if (keyName.StartsWith("NumPad", StringComparison.Ordinal) && keyName.Length == 7 && keyName[6] is >= '0' and <= '9')
            return (uint)(0xffb0 + (keyName[6] - '0'));

        return keyName switch
        {
            "Back" => XK_BackSpace,
            "Tab" => XK_Tab,
            "Return" or "Enter" => XK_Return,
            "Escape" => XK_Escape,
            "Space" => 0x20,
            "Delete" => XK_Delete,
            "Home" => XK_Home,
            "Left" => XK_Left,
            "Up" => XK_Up,
            "Right" => XK_Right,
            "Down" => XK_Down,
            "PageUp" or "Prior" => XK_Page_Up,
            "PageDown" or "Next" => XK_Page_Down,
            "End" => XK_End,
            "Insert" => XK_Insert,
            "CapsLock" or "Capital" => XK_Caps_Lock,
            "NumLock" => XK_Num_Lock,
            "Scroll" => XK_Scroll_Lock,
            "Pause" => XK_Pause,
            "PrintScreen" or "Snapshot" => XK_Print,
            "Apps" => XK_Menu,
            "OemTilde" or "Oem3" => shift ? (uint)'~' : '`',
            "OemMinus" => shift ? (uint)'_' : '-',
            "OemPlus" => shift ? (uint)'+' : '=',
            "OemOpenBrackets" => shift ? (uint)'{' : '[',
            "OemCloseBrackets" => shift ? (uint)'}' : ']',
            "OemPipe" or "Oem5" => shift ? (uint)'|' : '\\',
            "OemSemicolon" or "Oem1" => shift ? (uint)':' : ';',
            "OemQuotes" or "Oem7" => shift ? (uint)'"' : '\'',
            "OemComma" => shift ? (uint)'<' : ',',
            "OemPeriod" => shift ? (uint)'>' : '.',
            "OemQuestion" or "Oem2" => shift ? (uint)'?' : '/',
            "Add" => 0xffab,
            "Subtract" => 0xffad,
            "Multiply" => 0xffaa,
            "Divide" => 0xffaf,
            "Decimal" => 0xffae,
            _ => 0
        };
    }
}
