using Mt.App.Services;

namespace Mt.App.Tests;

public sealed class RecoveryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("rig-recovery").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void SavedStateSurvivesMixedUndoAndRedoAndRejectsANewBranch()
    {
        var session = new DocumentSession();
        var editor = session.Editor;
        editor.AddMotion("nod", "character", 1);
        editor.SetDuration("nod", 2);
        session.Save(Path.Combine(_dir, "saved.motion-authoring.json"));
        editor.RenameMotion("nod", "wave");
        editor.SetDuration("wave", 3);
        editor.Undo();
        Assert.True(session.IsDirty);
        editor.Undo();
        Assert.False(session.IsDirty);
        editor.Undo();
        Assert.True(session.IsDirty);
        editor.Redo();
        Assert.False(session.IsDirty);
        editor.Redo();
        editor.Redo();
        Assert.True(session.IsDirty);
        Assert.Equal(3f, editor.Document.Find("wave")!.Duration);
        editor.Undo();
        editor.Undo();
        editor.Undo();
        editor.SetDuration("nod", 4);
        Assert.True(session.IsDirty);
        Assert.False(editor.CanRedo);
    }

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
    public void EditThenUndoInvalidatesTheOfferEvenWhenDocumentIsClean()
    {
        var writer = new DocumentSession { RecoveryFolder = _dir };
        writer.Editor.AddMotion("prior", "character", 1);
        var reader = new DocumentSession { RecoveryFolder = _dir };
        var draft = writer.AutoSave()!;
        Assert.Equal(draft, reader.NewerAutoSave());

        reader.Editor.AddMotion("new", "character", 2);
        reader.Editor.Undo();
        Assert.False(reader.IsDirty);
        Assert.Throws<IOException>(reader.RecoverAutoSave);
        Assert.True(File.Exists(draft));
        reader.Editor.Redo();
        Assert.NotNull(reader.Editor.Document.Find("new"));
    }

    [Fact]
    public void StaleAnswerCannotTargetANewerUnsavedDraft()
    {
        var writer = new DocumentSession { RecoveryFolder = _dir };
        writer.Editor.AddMotion("a", "character", 1);
        var reader = new DocumentSession { RecoveryFolder = _dir };
        string file = writer.AutoSave()!;
        Assert.Equal(file, reader.NewerAutoSave());
        writer.Editor.SetDuration("a", 3);
        Assert.Equal(file, writer.AutoSave());
        Assert.Throws<DocumentSession.AutoSaveChangedException>(reader.DiscardAutoSave);
        Assert.Throws<IOException>(reader.DiscardAutoSave);
        Assert.Equal(file, reader.NewerAutoSave());
        reader.RecoverAutoSave();
        Assert.Equal(3, reader.Editor.Document.Find("a")!.Duration);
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
