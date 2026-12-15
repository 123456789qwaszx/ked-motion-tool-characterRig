using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Mt.App.Services;
using Mt.App.Views;
using Mt.Authoring.Settings;

namespace Mt.App.Tests;

public sealed class WorkspaceProfileTests
{
    private static void Shot(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        if (RenderShots.Directory is not { } dir) return;
        Directory.CreateDirectory(dir);
        using var image = window.CaptureRenderedFrame()!;
        image.Save(Path.Combine(dir, name + ".png"), new PngBitmapEncoderOptions());
    }

    [Fact]
    public void LayoutAndComparisonDoNotChangeAuthoringState()
    {
        HeadlessUi.Run(() =>
        {
            var dir = Directory.CreateTempSubdirectory("rig-views");
            string settings = Path.Combine(dir.FullName, "settings.json");
            var w = new MainWindow(settings) { Width = 1280, Height = 720 };
            try
            {
                w.Show();
                string? photo = null;
                if (RenderShots.Enabled)
                {
                    photo = Path.Combine(EmojiExampleWindow.RepoRoot(), "docs", "guide", "art", "portrait.png");
                    w.Session.SetPortrait("s1", photo);
                }
                w.AddPresetFromForm("bow");
                w.AddPresetFromForm("nod");
                w.SelectControllerInHierarchy("s1", "body");
                w.Viewport.ScrubTo(8d / 30);
                long revision = w.Session.Editor.Revision;
                w.ChooseWorkspace(WorkspaceKind.Graph);
                Shot(w, "graph");
                Assert.True(w.Graph.Bounds.Height > w.Viewport.Bounds.Height);
                w.ToggleSide(false);
                w.ChooseWorkspace(WorkspaceKind.Timing);
                Shot(w, "timing");
                Assert.True(w.Dope.Bounds.Width > 0);
                w.ChooseWorkspace(WorkspaceKind.Preview);
                Shot(w, "preview");
                Assert.True(w.Viewport.CleanPreview);
                w.ChooseWorkspace(WorkspaceKind.Animation);
                w.FocusArea(3);
                w.FocusArea(0);
                Shot(w, "animation");
                Assert.False(w.Viewport.CleanPreview);
                Assert.Equal("nod", w.SelectedMotion);
                var cue = new MotionCue(1, "nod", "s1", "sample", "a", "02", 16, true, false, true, 1.2f, .7f);
                string encoded = Convert.ToBase64String(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(cue));
                Assert.Equal(cue, MotionCue.Decode(encoded, "nod"));
                Assert.Null(MotionCue.Decode(encoded, "bow"));
                Assert.Null(MotionCue.Decode("?", "nod"));
                var nod = w.Session.Editor.Document.Find("nod")!;
                var compare = new MotionComparison(w.Session, nod, nod, photo, cue, false);
                compare.Show(w);
                var views = compare.GetVisualDescendants().OfType<ViewportView>().ToArray();
                Assert.Equal(2, views.Length);
                Assert.Equal(nod.Duration * 1.2, views[1].Clock.Duration, 5);
                Assert.True(views[1].TemplateTree!.GetState("s1/CharacterPortrait_Mirror").LocalScale.X < 0);
                Assert.Equal(-112f, views[1].TemplateTree!.GetState("s1/CharacterPortrait_DepthOffset").AnchoredPosition.Y, 3);
                Assert.Equal(1.09602f, views[1].TemplateTree!.GetState("s1/CharacterPortrait_DepthScale").LocalScale.X, 5);
                foreach (var v in views) v.ScrubTo(.25);
                Shot(compare, "comparison");
                compare.Close();
                w.Compare(seam: true);
                Dispatcher.UIThread.RunJobs();
                w.ChooseWorkspace(WorkspaceKind.Composition);
                Assert.Equal(WorkMode.Clip, w.Mode);
                Assert.Equal(revision, w.Session.Editor.Revision);
                w.ChooseWorkspace(WorkspaceKind.Graph);
            }
            finally
            {
                w.Close();
                var saved = ToolSettings.Load(settings);
                Assert.Equal(WorkspaceKind.Graph, saved.Workspace);
                Assert.True(saved.Layouts[WorkspaceKind.Graph].HideRight);
                dir.Delete(true);
            }
        });
    }
}
