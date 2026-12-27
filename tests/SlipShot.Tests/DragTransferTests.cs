using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SlipShot.Core;
using SlipShot.Services;
using NUnit.Framework;

namespace SlipShot.Tests;

[TestFixture, Apartment(ApartmentState.STA), NonParallelizable]
public sealed class DragTransferTests
{
    private string directory = "";

    [SetUp]
    public void CreateTestDirectory()
    {
        string parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "test-temp"));
        directory = Path.GetFullPath(Path.Combine(parent, Guid.NewGuid().ToString("N")));
        Assert.That(directory.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), Is.True);
        Directory.CreateDirectory(directory);
    }

    [TearDown]
    public void RemoveOnlyTestDirectory()
    {
        string parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "test-temp")) + Path.DirectorySeparatorChar;
        if (Path.GetFullPath(directory).StartsWith(parent, StringComparison.OrdinalIgnoreCase) && Directory.Exists(directory))
            Directory.Delete(directory, true);
    }

    [Test]
    public void StoreConstructionDoesNotCreateAnyImageOrDirectory()
    {
        string destination = Path.Combine(directory, "drag-out");
        _ = new DragTransferStore(destination);
        Assert.That(Directory.Exists(destination), Is.False);
        Assert.That(Directory.GetFileSystemEntries(directory), Is.Empty);
    }

    [Test]
    public void PayloadContainsOnlyExportPixelsInFileBitmapAndPngFormats()
    {
        const string sourceTag = "/tEXt/{str=Description}";
        var metadata = new BitmapMetadata("png");
        metadata.SetQuery(sourceTag, "private source description");
        BitmapFrame source = BitmapFrame.Create(CoreTests.Image(8, 7), CoreTests.Image(2, 2), metadata, null);
        var document = new EditDocument(source);
        document.Commit(new DocumentState(new Rect(1, 1, 6, 5), new[]
        {
            new Annotation(Guid.NewGuid(), ToolKind.Redaction, new Rect(2, 2, 3, 2), Colors.Transparent, 1)
        }));
        using DragTransferLease lease = new DragTransferStore(directory).Prepare(DocumentRenderer.Render(document));
        Assert.That(lease.Data.GetFormats(false), Is.EquivalentTo(new[] { DataFormats.FileDrop, DataFormats.Bitmap, "PNG" }));
        Assert.That(lease.Data.GetData(DataFormats.FileDrop, false), Is.EqualTo(new[] { lease.FilePath }));
        Assert.That(Path.GetDirectoryName(lease.FilePath), Is.EqualTo(directory));
        Assert.That(Path.GetExtension(lease.FilePath), Is.EqualTo(".png"));
        var png = (MemoryStream)lease.Data.GetData("PNG", false);
        Assert.That(png.ToArray(), Is.EqualTo(File.ReadAllBytes(lease.FilePath)));
        png.Position = 0;
        BitmapFrame encoded = BitmapDecoder.Create(png, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        using var file = File.OpenRead(lease.FilePath);
        BitmapFrame saved = BitmapDecoder.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        var bitmap = (BitmapSource)lease.Data.GetData(DataFormats.Bitmap, false);
        foreach (BitmapSource output in new BitmapSource[] { encoded, saved, bitmap })
        {
            Assert.That(output.PixelWidth, Is.EqualTo(6));
            Assert.That(output.PixelHeight, Is.EqualTo(5));
            Assert.That(output is BitmapFrame frame ? frame.Thumbnail : null, Is.Null);
            Assert.That(output.Metadata is BitmapMetadata tags && tags.ContainsQuery(sourceTag), Is.False);
            byte[] actual = new byte[6 * 5 * 4];
            new FormatConvertedBitmap(output, PixelFormats.Bgra32, null, 0).CopyPixels(actual, 6 * 4, 0);
            for (int y = 0; y < 5; y++)
            for (int x = 0; x < 6; x++)
            {
                int offset = (y * 6 + x) * 4;
                byte expected = x >= 1 && x < 4 && y >= 1 && y < 3 ? (byte)0 : (byte)255;
                Assert.That(actual.Skip(offset).Take(4), Is.EqualTo(new[] { expected, expected, expected, (byte)255 }));
            }
        }
    }

    [Test]
    public void AcceptedDropCanReadFileAndPngAfterDragScopeEnds()
    {
        var store = new DragTransferStore(directory);
        DragTransferLease lease = store.Prepare(CoreTests.Image(17, 13));
        byte[] expected = File.ReadAllBytes(lease.FilePath);
        lease.Complete(true);
        lease.Dispose();
        lease.Dispose();
        Assert.That(File.ReadAllBytes(lease.FilePath), Is.EqualTo(expected));
        Assert.That(((MemoryStream)lease.Data.GetData("PNG", false)).CanRead, Is.True);
        using DragTransferLease later = new DragTransferStore(directory).Prepare(CoreTests.Image());
        Assert.That(File.ReadAllBytes(lease.FilePath), Is.EqualTo(expected));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CancelledOrInterruptedDragDeletesOnlyItsTemporaryFile(bool complete)
    {
        string unrelated = Path.Combine(directory, "saved-by-user.png");
        File.WriteAllText(unrelated, "keep me");
        DragTransferLease lease = new DragTransferStore(directory + Path.DirectorySeparatorChar).Prepare(CoreTests.Image());
        if (complete) lease.Complete(false);
        lease.Dispose();
        Assert.That(File.Exists(lease.FilePath), Is.False);
        Assert.That(File.ReadAllText(unrelated), Is.EqualTo("keep me"));
    }

    [Test]
    public void ExpirySweepsOnlyOwnedFilesAndNeverAnActiveLease()
    {
        var store = new DragTransferStore(directory);
        using DragTransferLease active = store.Prepare(CoreTests.Image());
        string expired;
        using (DragTransferLease accepted = store.Prepare(CoreTests.Image()))
        {
            accepted.Complete(true);
            // Give it its real age in the name too, so the next drag cannot reuse the freed name.
            expired = Path.Combine(directory, "SlipShot_2026-01-02_03-04-05.png");
            File.Move(accepted.FilePath, expired);
        }
        string unrelated = Path.Combine(directory, ".leftshot-drag-user-image.png");
        File.WriteAllText(unrelated, "keep me");
        string child = Path.Combine(directory, "child");
        Directory.CreateDirectory(child);
        string nested = Path.Combine(child, Path.GetFileName(expired));
        File.WriteAllText(nested, "keep nested");
        DateTime old = DateTime.UtcNow.AddDays(-2);
        foreach (string path in new[] { active.FilePath, expired, unrelated, nested }) File.SetLastWriteTimeUtc(path, old);
        using DragTransferLease next = store.Prepare(CoreTests.Image());
        Assert.That(File.Exists(expired), Is.False);
        Assert.That(File.Exists(active.FilePath), Is.True);
        Assert.That(File.ReadAllText(unrelated), Is.EqualTo("keep me"));
        Assert.That(File.ReadAllText(nested), Is.EqualTo("keep nested"));
        active.Complete(true);
        Assert.That(File.GetLastWriteTimeUtc(active.FilePath), Is.GreaterThan(old.AddDays(1)));
    }

    [Test]
    public void DraggedFilesGetReadableDatedNamesThatNeverCollide()
    {
        var store = new DragTransferStore(directory);
        using DragTransferLease first = store.Prepare(CoreTests.Image(1, 1));
        using DragTransferLease second = store.Prepare(CoreTests.Image(1, 1));
        foreach (DragTransferLease lease in new[] { first, second })
            Assert.That(Path.GetFileName(lease.FilePath), Does.Match(@"^SlipShot_\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d(-\d+)?\.png$"));
        Assert.That(second.FilePath, Is.Not.EqualTo(first.FilePath));
    }

    [Test]
    public void PngEncodedAheadOfTheDragIsHandedOverByteForByte()
    {
        BitmapSource image = CoreTests.Image(17, 13);
        image.Freeze();
        byte[] png = Task.Run(() => ImageFiles.EncodePng(image)).GetAwaiter().GetResult();
        using DragTransferLease lease = new DragTransferStore(directory).Prepare(image, png);
        Assert.That(File.ReadAllBytes(lease.FilePath), Is.EqualTo(png));
        Assert.That(((MemoryStream)lease.Data.GetData("PNG", false)).ToArray(), Is.EqualTo(png));
    }

    [Test]
    public void SweepRecognizesOldAndNewNamesButNotSavedCaptures()
    {
        string[] owned = { ".leftshot-drag-" + Guid.NewGuid().ToString("N") + ".png", "SlipShot_2026-01-02_03-04-05.png", "SlipShot_2026-01-02_03-04-05-2.png" };
        string[] kept = { "SlipShot_2026-01-02_03-04-05_001.png", "SlipShot_2026-01-02_03-04-05-2 copy.png", "SlipShot_mine.png" };
        foreach (string name in owned.Concat(kept))
        {
            File.WriteAllText(Path.Combine(directory, name), "old");
            File.SetLastWriteTimeUtc(Path.Combine(directory, name), DateTime.UtcNow.AddDays(-2));
        }
        using DragTransferLease next = new DragTransferStore(directory).Prepare(CoreTests.Image(1, 1));
        Assert.That(Directory.GetFiles(directory).Select(Path.GetFileName), Is.EquivalentTo(kept.Append(Path.GetFileName(next.FilePath))));
    }

    [Test]
    public void FullFileCountDropsTheOldestReleasedTransferInsteadOfRefusing()
    {
        var store = new DragTransferStore(directory);
        using DragTransferLease active = store.Prepare(CoreTests.Image(1, 1));
        for (int i = 1; i < 1024; i++)
            File.Copy(active.FilePath, Path.Combine(directory, ".leftshot-drag-" + Guid.NewGuid().ToString("N") + ".png"));
        string[] others = Directory.GetFiles(directory).Where(path => path != active.FilePath).ToArray();
        File.SetLastWriteTimeUtc(active.FilePath, DateTime.UtcNow.AddHours(-4));
        File.SetLastWriteTimeUtc(others[0], DateTime.UtcNow.AddHours(-3));
        File.SetLastWriteTimeUtc(others[1], DateTime.UtcNow.AddHours(-2));
        // A receiving app still reading the oldest file keeps it; the next oldest makes room.
        using var reader = new FileStream(others[0], FileMode.Open, FileAccess.Read, FileShare.Read);
        using DragTransferLease next = store.Prepare(CoreTests.Image(1, 1));
        Assert.That(File.Exists(active.FilePath), Is.True);
        Assert.That(others.Where(path => !File.Exists(path)), Is.EqualTo(new[] { others[1] }));
        Assert.That(File.Exists(next.FilePath), Is.True);
    }

    [Test]
    public void MoreThanThirtyTwoHealthyHandoffsRemainAvailableWithinByteBudget()
    {
        var store = new DragTransferStore(directory);
        for (int i = 0; i < 33; i++)
        {
            using DragTransferLease lease = store.Prepare(CoreTests.Image(1, 1));
            lease.Complete(true);
        }
        Assert.That(Directory.GetFiles(directory), Has.Length.EqualTo(33));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FullByteBudgetDropsOldFilesButRefusesWhenTheyAreStillInUse(bool inUse)
    {
        string retained = Path.Combine(directory, ".leftshot-drag-" + Guid.NewGuid().ToString("N") + ".png");
        using (var file = new FileStream(retained, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            file.SetLength(1024L * 1024 * 1024 - 1);
        var store = new DragTransferStore(directory);
        if (inUse)
        {
            using var reader = new FileStream(retained, FileMode.Open, FileAccess.Read, FileShare.Read);
            Assert.Throws<IOException>(() => store.Prepare(CoreTests.Image(1, 1)));
            Assert.That(Directory.GetFiles(directory), Is.EqualTo(new[] { retained }));
            return;
        }
        using DragTransferLease next = store.Prepare(CoreTests.Image(1, 1));
        Assert.That(Directory.GetFiles(directory), Is.EqualTo(new[] { next.FilePath }));
    }

    [Test]
    public void UnwritableDestinationDoesNotReturnAPayloadOrDamageExistingFile()
    {
        string blocked = Path.Combine(directory, "drag-out");
        File.WriteAllText(blocked, "keep me");
        var store = new DragTransferStore(blocked);
        Exception? error = Assert.Catch(() => store.Prepare(CoreTests.Image()));
        Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
        Assert.That(File.ReadAllText(blocked), Is.EqualTo("keep me"));
        Assert.That(Directory.GetFiles(directory), Is.EqualTo(new[] { blocked }));
    }
}
