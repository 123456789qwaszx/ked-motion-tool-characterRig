using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Settings;

namespace Mt.App.Tests;

public class WorkspaceTests
{
    private static void Run(Action<MainWindow, string> check)
    {
        HeadlessUi.Run(() =>
        {
            string dir = Directory.CreateTempSubdirectory("ked-rig-").FullName;
            var window = new MainWindow(Path.Combine(dir, "settings.json")) { Width = 960, Height = 600 };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                check(window, dir);
            }
            finally
            {
                window.Close();
                Directory.Delete(dir, true);
            }
        });
    }

    [Fact]
    public void NarrowWindowsKeepInspectorAndIssuesInsideBounds()
    {
        Run((w, _) =>
        {
            w.OpenDocument(Path.Combine(EmojiExampleWindow.RepoRoot(), "library", "cards.motion-authoring.json"), "g02_nod");
            Assert.Equal("g02_nod", w.SelectedMotion);
            var drawer = w.FindControl<Border>("ProblemDrawer")!;
            var shell = w.FindControl<Grid>("Shell")!;
            var tools = w.FindControl<StackPanel>("Toolbar")!;
            foreach (var size in new[] { (960,600), (1280,720), (1400,860) })
            {
                w.Width = size.Item1;
                w.Height = size.Item2;
                Dispatcher.UIThread.RunJobs();
                Assert.True(tools.Bounds.Width <= w.Bounds.Width);
                Assert.True(shell.ColumnDefinitions.Sum(c => c.ActualWidth) <= w.Bounds.Width + 1);
                var before = w.Viewport.Bounds;
                drawer.IsVisible = true;
                Dispatcher.UIThread.RunJobs();
                Assert.True(drawer.Bounds.Height <= 200);
                Assert.Equal(before, w.Viewport.Bounds);
                drawer.IsVisible = false;
                if (RenderShots.Directory is { } directory)
                {
                    Directory.CreateDirectory(directory);
                    Dispatcher.UIThread.RunJobs();
                    using var frame = w.CaptureRenderedFrame()!;
                    frame.Save(Path.Combine(directory, $"workspace-{size.Item1}.png"), new PngBitmapEncoderOptions());
                }
            }
        });
    }

    [Fact]
    public void WorkspaceChangesOnlyViewAndKeepsSelectionOnFilter()
    {
        Run((w, _) =>
        {
            w.AddPresetFromForm("bow");
            w.AddPresetFromForm("nod");
            long before = w.Session.Editor.Revision;
            var search = w.GetVisualDescendants().OfType<TextBox>().Single(b => b.PlaceholderText == "모션 이름 · 분류 검색");
            search.Text = "bow";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("nod", w.Viewport.MotionName);
            w.Viewport.FramePortrait(0.3);
            w.Viewport.Onion = w.Viewport.Trail = true;
            w.FocusArea(2);
            w.ToggleSplit();
            Dispatcher.UIThread.RunJobs();
            Assert.True(w.Graph.Bounds.Height > 0);
            w.ToggleSplit();
            w.FocusArea(1);
            w.FocusArea(0);
            w.SwitchWorkModeFromForm(WorkMode.Clip);
            Assert.Null(w.Viewport.MotionName);
            w.SwitchWorkModeFromForm(WorkMode.Motion);
            Assert.Equal("nod", w.SelectedMotion);
            Assert.Equal(before, w.Session.Editor.Revision);
        });
    }

    [Fact]
    public void DuplicateIsIndependentAndTimeMoveIsAtomic()
    {
        Run((w, _) =>
        {
            string name = w.AddPresetFromForm("nod");
            var editor = w.Session.Editor;
            string copy = editor.DuplicateMotion(name);
            w.SelectMotion(copy);
            var curve = new CurveRef("CharacterPortrait_Track_Move", ChannelKind.Position, Axis.Y);
            var original = curve.Resolve(editor.Document.Find(name)!)!.Keys;
            var keys = curve.Resolve(editor.Document.Find(copy)!)!.Keys;
            Assert.NotSame(keys[0], original[0]);
            w.Graph.Select([new KeyRef(curve, 0), new KeyRef(curve, 1)], additive: false);
            long before = editor.Revision;
            w.MoveKeyTime("-=1f");
            Assert.Equal(before, editor.Revision);
            w.MoveKeyTime("+=1f");
            Assert.Equal(before + 1, editor.Revision);
            Assert.Equal(2, w.Graph.Selection.Count);
            Assert.Equal(1f / 30, curve.Resolve(editor.Document.Find(copy)!)!.Keys[0].T, 5);
            Assert.Equal(0, original[0].T);
            editor.Undo();
            Assert.Equal(0, curve.Resolve(editor.Document.Find(copy)!)!.Keys[0].T);
        });
    }

    [Fact]
    public void ProjectImagesNeverOverwriteAndSelectionSurvivesReopen()
    {
        Run((w, dir) =>
        {
            File.WriteAllText(Path.Combine(dir, "ked-project.json"), "{}");
            var folder = Directory.CreateDirectory(Path.Combine(dir, "motions")).FullName;
            string source = Path.Combine(dir, "image.png");
            File.WriteAllBytes(source, [1, 2]);
            var doc = Path.Combine(folder, "test.motion-authoring.json");
            w.AddPresetFromForm("bow");
            w.AddPresetFromForm("nod");
            w.Session.Save(doc);
            w.OpenDocument(doc, "nod");
            Assert.Equal("nod", w.Viewport.MotionName);
            string target = Path.GetFullPath(w.ImportPicture(source), folder);
            Assert.Equal(Path.Combine(dir, "assets", "emojis", "image.png"), target);
            w.ImportPicture(source);
            File.WriteAllBytes(source, [3]);
            Assert.Throws<IOException>(() => w.ImportPicture(source));
            Assert.Equal(new byte[] { 1, 2 }, File.ReadAllBytes(target));
            w.OpenDocument(doc);
            Assert.Equal("nod", w.SelectedMotion);
            Assert.False(w.Session.IsDirty);
        });
    }
}
