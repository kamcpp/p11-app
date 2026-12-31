using NUnit.Framework;

/// <summary>Which device draws the lighter picture (P11 todo 2.34): an older phone only.</summary>
public class MatchQualityTests
{
    [Test]
    public void OnlyAnOlderPhoneDrawsTheLighterPicture()
    {
        Assert.AreEqual(MatchQuality.Level.Light, MatchQuality.For(true, 3700), "an iPhone 12");
        Assert.AreEqual(MatchQuality.Level.Full, MatchQuality.For(true, 5500), "a phone of 6 GB");
        Assert.AreEqual(MatchQuality.Level.Full, MatchQuality.For(true, 11500), "an iPhone 17 Pro Max");
        Assert.AreEqual(MatchQuality.Level.Full, MatchQuality.For(false, 4000), "a computer, whatever its memory");
    }

    [Test]
    public void TheDevicesReadingsUnderMonitoring()
    {
        CollectionAssert.AreEqual(new[] { ("Frames a second", "58"), ("Slowest frame", "34 ms"), ("Memory left", "1,204 MB") },
            MatchMeter.Rows(58.2f, .034f, 1204, true));
        CollectionAssert.AreEqual(new[] { ("Frames a second", "–"), ("Slowest frame", "–"), ("Memory used", "–") },
            MatchMeter.Rows(0, 0, -1, false), "nothing read yet");
    }
}
