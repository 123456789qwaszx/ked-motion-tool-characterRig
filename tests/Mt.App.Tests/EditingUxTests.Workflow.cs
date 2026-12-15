using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Mt.App.Services;
using Mt.Authoring.Delivery;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Preview;
using Mt.Authoring.Serialization;
using Mt.Authoring.Settings;

namespace Mt.App.Tests;

public sealed partial class EditingUxTests
{
    [Fact]
    public void RetimedNodSurvivesRecoveryAndDeliveryWithoutChangingOtherAssets() => HeadlessUi.Run(() =>
    {
        var project = Directory.CreateTempSubdirectory("rig-workflow-");
        const string name = "g02_nod";
        try
        {
            string document = Path.Combine(project.CreateSubdirectory("motions").FullName, "연출 카드.motion-authoring.json");
            string settings = Path.Combine(project.FullName, "settings.json");
            string game = project.CreateSubdirectory("game").FullName;
            string motions = Path.Combine(game, "motions.json");
            string emojis = Path.Combine(game, "emojis.json");
            File.WriteAllText(Path.Combine(project.FullName, "ked-project.json"), "{}");
            File.Copy(Path.Combine(EmojiExampleWindow.RepoRoot(), "library", "cards.motion-authoring.json"), document);
            GameTargets.Point(document, motions, emojis);

            var w = new MainWindow(settings, document, name) { Width = 1280, Height = 720 };
            string draft;
            byte[] originalEmojis;
            string originalMotions;
            try
            {
                w.Show();
                w.Session.Save();
                originalEmojis = File.ReadAllBytes(emojis);
                originalMotions = File.ReadAllText(motions);
                w.ChooseWorkspace(WorkspaceKind.Graph);
                w.SelectControllerInHierarchy("s1", "body");
                Dispatcher.UIThread.RunJobs();
                w.Graph.Focus();
                w.Graph.Selection.Set([new KeyRef(Body, 2)]);
                Assert.Equal(8d / 30, BodyKeys(w)[2].T, 5);
                w.KeyPressQwerty(PhysicalKey.Period, RawInputModifiers.Shift);
                w.KeyPressQwerty(PhysicalKey.Period, RawInputModifiers.Shift);
                Assert.Equal(10d / 30, BodyKeys(w)[2].T, 5);
                w.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
                Assert.Equal(9d / 30, BodyKeys(w)[2].T, 5);
                w.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.Control);
                Assert.Equal(10d / 30, BodyKeys(w)[2].T, 5);
                // 원본보다 뒤에 저장한 복구본을 만든다. 파일 시스템의 시각 정밀도에 의존하지 않는다.
                File.SetLastWriteTimeUtc(document, DateTime.UtcNow.AddMinutes(-5));
                draft = Assert.IsType<string>(w.Session.AutoSave());
                Assert.Equal(originalMotions, File.ReadAllText(motions));
            }
            finally { w.Close(); }

            var reopened = new MainWindow(settings, document, name) { AsksBeforeDiscard = true };
            try
            {
                reopened.Show();
                Assert.True(reopened.AutoSavePromptOpen);
                Assert.Equal(8d / 30, BodyKeys(reopened)[2].T, 5);
                reopened.AnswerAutoSaveFromForm("recover");
                reopened.SelectMotion(name);
                Assert.True(reopened.Session.IsDirty);
                Assert.Equal(10d / 30, BodyKeys(reopened)[2].T, 5);
                Assert.True(File.Exists(draft));
                reopened.Graph.Focus();
                reopened.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
                Assert.False(reopened.Session.IsDirty);
                Assert.False(File.Exists(draft));
                Assert.Equal(2, reopened.Session.LastDelivery.Count);
                Assert.All(reopened.Session.LastDelivery, result => Assert.True(result.Ok, result.Message));
                Assert.Equal(originalEmojis, File.ReadAllBytes(emojis));
                Assert.True(MotionsJson.TryRead(originalMotions, out var before, out _));
                Assert.True(MotionsJson.TryRead(File.ReadAllText(motions), out var after, out _));
                Assert.Equal(MotionsJson.Write(before.Where(m => m.Name != name).ToList()),
                    MotionsJson.Write(after.Where(m => m.Name != name).ToList()));
                var body = after.Single(m => m.Name == name).Channels.Single(c => c.Node == Body.Node);
                Assert.Equal(10d / 30, body.Y[2].Time, 5);
                var check = new DocumentSession();
                check.Open(document);
                Assert.Equal(10d / 30, Body.Resolve(check.Editor.Document.Find(name)!)!.Keys[2].T, 5);
                Assert.Null(check.NewerAutoSave());
            }
            finally
            {
                reopened.AsksBeforeDiscard = false;
                reopened.Close();
            }
        }
        finally { project.Delete(true); }
    });

    [Fact]
    public void RepeatedClipPlaybackKeepsEditorsTogetherAndDoesNotWriteKeys() => InEditor(w =>
    {
        PlaceNod(w);
        w.UpdateSelectedClipBlock(b => b.Repeat = 3);
        var editor = w.Session.Editor;
        var before = MotionDocumentJson.Write(editor.Document);
        long state = editor.StateId;
        var view = w.Viewport;
        view.Mode = PlaybackMode.Loop;
        view.SetRange(.1, 1.6);
        view.ScrubTo(.1);
        view.PlayWholeFrames = true;
        view.Play();
        try
        {
            // 한 블록 15프레임씩 세 회차. 15, 30에서는 직전 끝 키를 편집하고 45에서 처음으로 감는다.
            for (int frame = 1; frame <= 45 * 3; frame++)
            {
                view.Advance(1d / 30);
                int local = frame % 45;
                Assert.Equal(.1 + local / 30d, view.Time, 5);
                AssertEditorTime(w, local == 0 ? 0 : ((local - 1) % 15 + 1) / 30d);
                if (frame % 15 == 0) Assert.NotNull(view.CurrentPose());
            }
        }
        finally { view.Pause(); }
        Assert.Equal(state, editor.StateId);
        Assert.Equal(before, MotionDocumentJson.Write(editor.Document));
    });
}
