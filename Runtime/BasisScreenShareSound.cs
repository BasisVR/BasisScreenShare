using System.Collections.Generic;

/// <summary>Which sounds a source can be shared with. One choice on the page stands for the two saved settings.</summary>
public static class BasisScreenShareSound
{
    public const string Off = "off", Program = BasisScreenShareSettings.AudioApplication, Computer = BasisScreenShareSettings.AudioSystem;

    /// <summary>Only a window belongs to a program, and only these two systems can tell its sound from the rest.</summary>
    public static bool CanPickProgram(BasisScreenShareNative.Source source, bool windowsOrMac)
    {
        return windowsOrMac && source != null && !source.IsCamera && !source.IsPortal && !source.IsMonitor;
    }

    public static List<string> Choices(bool canPickProgram)
    {
        return canPickProgram ? new List<string> { Off, Program, Computer } : new List<string> { Off, Computer };
    }

    public static string Shown(bool canPickProgram, bool on, string saved)
    {
        if (!on)
        {
            return Off;
        }
        return canPickProgram && saved != Computer ? Program : Computer;
    }

    /// <summary>What to save as the source. A choice the source does not offer leaves the saved one for the next window.</summary>
    public static string Saved(bool canPickProgram, string choice, string saved)
    {
        if (!canPickProgram || choice == Off)
        {
            return saved;
        }
        if (choice == Computer)
        {
            return Computer;
        }
        return saved == Computer ? Program : saved;
    }

    /// <summary>Linux can only share the whole computer and refuses every other value.</summary>
    public static string Sent(bool linux, string saved) => linux ? Computer : saved;
}
