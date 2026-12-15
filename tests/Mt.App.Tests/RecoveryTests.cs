using Mt.App.Services;

namespace Mt.App.Tests;

public sealed class RecoveryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("rig-recovery").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void TwoWritersKeepTheirOwnDraftsAndCannotOverwriteAnExternalSave()
    {
        string file = Path.Combine(_dir, "a.motion-authoring.json");
        var a = new DocumentSession();
        var b = new DocumentSession();
        a.Editor.AddMotion("base", "character", 1);
        a.Save(file);
        b.Open(file);
        a.Editor.AddMotion("from_a", "character", 1);
        b.Editor.AddMotion("from_b", "character", 1);
        string draftA = a.AutoSave()!, draftB = b.AutoSave()!;
        Assert.NotEqual(draftA, draftB);
        a.Save();
        Assert.False(File.Exists(draftA));
        Assert.True(File.Exists(draftB));
        Assert.True(b.ExternallyChanged);
        Assert.Throws<IOException>(() => b.Save());
        Assert.True(b.IsDirty);
        Assert.Contains("from_a", File.ReadAllText(file));
        b.Save(Path.Combine(_dir, "copy.motion-authoring.json"));
        Assert.False(File.Exists(draftB));
        File.Delete(file);
        Assert.Throws<IOException>(() => a.Save());
    }

    [Fact]
    public void RecoverBeforeFirstSave()
    {
        var a = new DocumentSession { RecoveryFolder = _dir };
        a.Editor.AddMotion("test", "character", 1);
        var path = a.AutoSave();
        var b = new DocumentSession { RecoveryFolder = _dir };
        Assert.Equal(path, b.NewerAutoSave());
        b.RecoverAutoSave();
        Assert.Null(b.DocumentPath);
        Assert.NotNull(b.Editor.Document.Find("test"));
        Assert.True(b.IsDirty);
        b.Save(Path.Combine(_dir, "kept.motion-authoring.json"));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void ForwardToExistingWindow()
    {
        string file = Path.Combine(_dir, "공유 1.motion-authoring.json");
        DocumentRelay.Request? received = null;
        using var server = new DocumentRelay(file, r => received = r);
        var request = new DocumentRelay.Request("nod", "test");
        Assert.True(DocumentRelay.Forward(file, request));
        Assert.Equal(request, received);
    }
}
