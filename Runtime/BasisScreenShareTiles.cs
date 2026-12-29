using System.Collections.Generic;

/// <summary>Order and number of the source tiles, and what the tiles' pictures may be seen by.</summary>
public static class BasisScreenShareTiles
{
    public const int PerRow = 5, ClosedCount = PerRow * 2;

    /// <summary>Displays, then cameras, then windows. Within a kind the order of the list stays.</summary>
    public static void Sort(List<BasisScreenShareNative.Source> from, List<BasisScreenShareNative.Source> into)
    {
        into.Clear();
        for (int Rank = 0; Rank < 3; Rank++)
        {
            for (int Index = 0; Index < from.Count; Index++)
            {
                if (RankOf(from[Index]) == Rank)
                {
                    into.Add(from[Index]);
                }
            }
        }
    }

    private static int RankOf(BasisScreenShareNative.Source source) => source.IsMonitor || source.IsPortal ? 0 : source.IsCamera ? 1 : 2;

    /// <summary>The places that are shown. The picked one always is, and the last place is left for Show All.</summary>
    public static void Places(int count, int picked, bool all, List<int> into)
    {
        into.Clear();
        int shown = all || count <= ClosedCount ? count : ClosedCount - 1;
        for (int Index = 0; Index < shown; Index++)
        {
            into.Add(Index);
        }
        if (picked >= shown && picked < count)
        {
            into[shown - 1] = picked;
        }
    }

    /// <summary>Whether the people who watch this source could see the menu, and the pictures of all windows with it.</summary>
    public static bool ShowsMenu(BasisScreenShareNative.Source source, bool ownWindow)
    {
        return source != null && !source.IsCamera && (source.IsMonitor || source.IsPortal || ownWindow);
    }
}
