using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class BasisScreenSharePageTests
{
    private const string Auto = BasisScreenShareSettings.AudioAuto, Program = BasisScreenShareSound.Program, Computer = BasisScreenShareSound.Computer, Off = BasisScreenShareSound.Off;

    private static BasisScreenShareNative.Source Display(int number = 1) => new BasisScreenShareNative.Source { id = "monitor:" + number + ":X", kind = "monitor" };
    private static BasisScreenShareNative.Source Window(int number = 1) => new BasisScreenShareNative.Source { id = "window:" + number, kind = "window" };
    private static BasisScreenShareNative.Source Camera() => new BasisScreenShareNative.Source { id = "camera:1", kind = BasisScreenShareNative.CameraKind };
    private static BasisScreenShareNative.Source Portal() => new BasisScreenShareNative.Source { id = BasisScreenShareNative.PortalSource, kind = "portal" };

    [Test]
    public void OnlyAWindowOnWindowsOrMacOffersItsProgramsSound()
    {
        Assert.IsTrue(BasisScreenShareSound.CanPickProgram(Window(), true));
        Assert.IsFalse(BasisScreenShareSound.CanPickProgram(Window(), false));
        Assert.IsFalse(BasisScreenShareSound.CanPickProgram(Display(), true));
        Assert.IsFalse(BasisScreenShareSound.CanPickProgram(Camera(), true));
        Assert.IsFalse(BasisScreenShareSound.CanPickProgram(Portal(), true));
        Assert.IsFalse(BasisScreenShareSound.CanPickProgram(null, true));
        CollectionAssert.AreEqual(new[] { Off, Program, Computer }, BasisScreenShareSound.Choices(true));
        CollectionAssert.AreEqual(new[] { Off, Computer }, BasisScreenShareSound.Choices(false));
    }

    [TestCase(true, true, Auto, Program)]
    [TestCase(true, true, Program, Program)]
    [TestCase(true, true, Computer, Computer)]
    [TestCase(true, false, Computer, Off)]
    [TestCase(false, true, Auto, Computer)]
    [TestCase(false, true, Program, Computer)]
    [TestCase(false, false, Auto, Off)]
    public void TheChoiceShowsWhatTheSourceSends(bool program, bool on, string saved, string shown)
    {
        Assert.AreEqual(shown, BasisScreenShareSound.Shown(program, on, saved));
        CollectionAssert.Contains(BasisScreenShareSound.Choices(program), shown);
    }

    [TestCase(true, Program, Auto, Auto)]
    [TestCase(true, Program, Computer, Program)]
    [TestCase(true, Computer, Auto, Computer)]
    [TestCase(true, Off, Program, Program)]
    [TestCase(false, Computer, Auto, Auto)]
    [TestCase(false, Off, Program, Program)]
    public void PickingKeepsTheSavedSourceWhereItStillFits(bool program, string choice, string saved, string after)
    {
        Assert.AreEqual(after, BasisScreenShareSound.Saved(program, choice, saved));
    }

    [Test]
    public void LinuxIsNeverAskedForASoundItRefuses()
    {
        foreach (string saved in new[] { Auto, Program, Computer })
        {
            Assert.AreEqual(Computer, BasisScreenShareSound.Sent(true, saved));
            Assert.AreEqual(saved, BasisScreenShareSound.Sent(false, saved));
        }
    }

    [Test]
    public void StopLeavesTheScreenAndRemoveTakesItAway()
    {
        Assert.AreEqual(BasisScreenShareControls.Press.Stop, BasisScreenShareControls.MainPress(false, true));
        Assert.AreEqual(BasisScreenShareControls.Press.OpenPage, BasisScreenShareControls.MainPress(false, false));
        Assert.AreEqual(BasisScreenShareControls.Press.Stop, BasisScreenShareControls.BackPress(false, true));
        Assert.AreEqual(BasisScreenShareControls.Press.Remove, BasisScreenShareControls.BackPress(false, false));
        Assert.AreEqual(BasisScreenShareControls.Press.Hide, BasisScreenShareControls.BackPress(true, false));
    }

    [Test]
    public void AStoppedScreenIsStillThePlayersOwn()
    {
        Assume.That(BasisScreenShareClient.Local == null);
        GameObject made = new GameObject("Screen");
        try
        {
            BasisScreenShare screen = made.AddComponent<BasisScreenShare>();
            Assert.IsTrue(BasisScreenShareClient.RegisterLocal(screen));
            screen.StopSharing();
            Assert.IsTrue(screen != null);
            Assert.AreSame(screen, BasisScreenShareClient.Local);
            Assert.AreEqual(BasisScreenShare.ShareState.Idle, screen.State);
            BasisScreenShareClient.UnregisterLocal(screen);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(made);
        }
    }

    [Test]
    public void TilesAreSortedByKind()
    {
        List<BasisScreenShareNative.Source> from = new List<BasisScreenShareNative.Source> { Window(1), Display(1), Camera(), Window(2), Display(2) }, sorted = new List<BasisScreenShareNative.Source>();
        BasisScreenShareTiles.Sort(from, sorted);
        CollectionAssert.AreEqual(new[] { from[1], from[4], from[2], from[0], from[3] }, sorted);
    }

    [Test]
    public void ThePickedTileIsAlwaysShown()
    {
        List<int> places = new List<int>();
        BasisScreenShareTiles.Places(10, 9, false, places);
        Assert.AreEqual(10, places.Count);
        BasisScreenShareTiles.Places(18, 0, false, places);
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 }, places);
        BasisScreenShareTiles.Places(18, 15, false, places);
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 15 }, places);
        BasisScreenShareTiles.Places(18, 15, true, places);
        Assert.AreEqual(18, places.Count);
        BasisScreenShareTiles.Places(0, -1, false, places);
        Assert.AreEqual(0, places.Count);
    }

    [Test]
    public void OnlySourcesThatShowTheMenuTakeThePicturesAway()
    {
        Assert.IsTrue(BasisScreenShareTiles.ShowsMenu(Display(), false));
        Assert.IsTrue(BasisScreenShareTiles.ShowsMenu(Portal(), false));
        Assert.IsTrue(BasisScreenShareTiles.ShowsMenu(Window(), true));
        Assert.IsFalse(BasisScreenShareTiles.ShowsMenu(Window(), false));
        Assert.IsFalse(BasisScreenShareTiles.ShowsMenu(Camera(), false));
        Assert.IsFalse(BasisScreenShareTiles.ShowsMenu(null, false));
    }

    [Test]
    public void APictureFillsItsPlaceFromTheTop()
    {
        Assert.AreEqual(new Rect(0f, 0.5f, 1f, 0.5f), BasisScreenSharePicture.Fitted(2f, 1f, false));
        Assert.AreEqual(new Rect(0f, 0.5f, 1f, -0.5f), BasisScreenSharePicture.Fitted(2f, 1f, true));
        Assert.AreEqual(new Rect(0.25f, 0f, 0.5f, 1f), BasisScreenSharePicture.Fitted(1f, 2f, false));
        Assert.AreEqual(new Rect(0.25f, 1f, 0.5f, -1f), BasisScreenSharePicture.Fitted(1f, 2f, true));
    }

#if UNITY_EDITOR_WIN
    [Test]
    public void ASourceIdNamesItsHandle()
    {
        Assert.IsTrue(BasisScreenShareThumbnails.TryParse("monitor:65537:\\\\.\\DISPLAY1", out bool monitor, out IntPtr handle));
        Assert.IsTrue(monitor);
        Assert.AreEqual(new IntPtr(65537), handle);
        Assert.IsTrue(BasisScreenShareThumbnails.TryParse("window:1234", out monitor, out handle));
        Assert.IsFalse(monitor);
        Assert.AreEqual(new IntPtr(1234), handle);
        foreach (string id in new[] { null, "", "portal", "camera:5", "window:", "window:0", "window:abc" })
        {
            Assert.IsFalse(BasisScreenShareThumbnails.TryParse(id, out _, out _), id);
        }
    }

    [Test]
    public void PicturesStaySmallAndKeepTheirShape()
    {
        Assert.AreEqual(new Vector2Int(320, 180), BasisScreenShareThumbnails.Fit(3840, 2160));
        Assert.AreEqual(new Vector2Int(90, 180), BasisScreenShareThumbnails.Fit(1000, 2000));
        Assert.AreEqual(new Vector2Int(100, 50), BasisScreenShareThumbnails.Fit(100, 50));
    }
#endif
}
