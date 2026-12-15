using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Ked.Presentation.Core;
using Mt.App.Services;
using Mt.Authoring.Editing;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.App.Views;

// 두 독립적인 뷰를 한 시계로 구동한다. 편집기의 문서와 선택, 재생 범위는 바꾸지 않는다.
internal sealed class MotionComparison : Window
{
    public MotionComparison(DocumentSession session, MotionAsset before, MotionAsset after, string? photo, MotionCue? cue, bool seam)
    {
        Width = 980;
        Height = 570;
        MinWidth = 620;
        MinHeight = 390;
        Title = after.Name + (seam ? " · 연결 검사" : cue == null ? " · 수정 전후 비교" : " · Story Tools 연출 비교");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#151A23"));
        Bitmap? portrait = null;
        if (photo != null && File.Exists(photo))
        {
            try { portrait = new Bitmap(photo); }
            catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
            { session.SetStatus("초상을 읽을 수 없어 기본 실루엣으로 표시합니다."); }
        }

        var left = Create(before, new MotionPlay(before.PreviewMode));
        var right = Create(after, cue?.Play ?? new MotionPlay(after.PreviewMode));
        var views = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*") };
        void AddView(ViewportView view, string title, int column)
        {
            var panel = new DockPanel();
            var label = new TextBlock { Text = title, Foreground = Brushes.LightSteelBlue, Margin = new Thickness(0, 6) };
            DockPanel.SetDock(label, Dock.Top);
            panel.Children.Add(label);
            panel.Children.Add(view);
            Grid.SetColumn(panel, column);
            views.Children.Add(panel);
        }

        AddView(left, seam ? "마지막 키" : cue == null ? "기록한 기준" : "원본", 0);
        AddView(right, seam ? "반복 경계" : cue == null ? "현재 모션" : "대사 연출 적용", 2);
        double end = Math.Max(left.Clock.Duration, right.Clock.Duration);
        // 두 모션의 종료 시각이 달라도 공통 시계는 계속 흐른다. 짧은 쪽의 복원/유지를 확인한다.
        left.Clock.SetDuration(end);
        right.Clock.SetDuration(end);
        double span = seam ? Math.Min(0.25, after.Duration * 0.5) : end;
        var timeline = new Slider { Minimum = 0, Maximum = Math.Max(0.001, span), MinWidth = 140 };
        var time = new TextBlock { Margin = new Thickness(12, 0), Width = 86, VerticalAlignment = VerticalAlignment.Center };
        var play = new Button { Content = "일시 정지", MinWidth = 84 };
        var loop = new CheckBox { Content = "경계 반복", Margin = new Thickness(0, 0, 12, 0), IsChecked = seam };
        var controls = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var clock = Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000d / 60) };
        double phase = 0;
        bool updating = false;
        void Display(double seconds)
        {
            updating = true;
            phase = seconds;
            timeline.Value = phase;
            bool boundary = seam && loop.IsChecked == true;
            double t = boundary ? (phase < span ? after.Duration - span + phase : phase - span) : phase;
            left.ScrubTo(boundary ? after.Duration : seam ? after.Duration - span + phase : phase);
            right.ScrubTo(t);
            time.Text = $"{t:0.000} s";
            updating = false;
        }
        void ResetRange()
        {
            updating = true;
            timeline.Maximum = Math.Max(0.001, loop.IsChecked == true ? 2 * span : span);
            updating = false;
            Display(0);
        }
        loop.IsCheckedChanged += (_, _) => ResetRange();
        ResetRange();
        timer.Tick += (_, _) =>
        {
            double dt = clock.Elapsed.TotalSeconds;
            clock.Restart();
            Display((phase + dt) % timeline.Maximum);
        };
        void Pause()
        {
            timer.Stop();
            play.Content = "재생";
        }
        play.Click += (_, _) =>
        {
            if (timer.IsEnabled) Pause();
            else { clock.Restart(); timer.Start(); play.Content = "일시 정지"; }
        };
        timeline.ValueChanged += (_, _) =>
        {
            if (updating) return;
            Pause();
            Display(timeline.Value);
        };
        foreach (Control item in new Control[] { play, time, loop })
        {
            DockPanel.SetDock(item, Dock.Left);
            controls.Children.Add(item);
        }
        loop.IsVisible = seam;
        controls.Children.Add(timeline);
        string info = "같은 시각을 비교합니다. 수정 후 창을 다시 열면 최신 키를 반영합니다.";
        if (cue != null)
            info = $"{cue.Character ?? cue.Slot}  ·  {cue.Pose ?? "—"} / {cue.Face ?? "—"}  ·  깊이 {cue.Depth?.ToString() ?? "—"}  ·  " +
                $"{(cue.Left == true ? "왼쪽" : cue.Left == false ? "오른쪽" : "기본 방향")}  ·  {(cue.Absolute ? "절대값" : "상대값")}  ·  " +
                $"길이 ×{cue.Length}  ·  세기 ×{cue.Strength}  ·  {(cue.Flip ? "좌우 반전" : "반전 없음")}   (대본 순서 기준)";
        if (seam)
        {
            var issues = MotionTransforms.SeamDifferences(after);
            info = (after.End == MotionEnd.Restore ? "복원 · 종료 후 시작 자세로" : "유지 · 마지막 자세를 남김") +
                "   /   " + (issues.Length == 0 ? "키 경계에서 값과 기울기가 일치합니다." : string.Join("\n", issues));
        }
        loop.IsCheckedChanged += (_, _) =>
        {
            if (views.Children[0] is DockPanel l && l.Children[0] is TextBlock lTitle &&
                views.Children[1] is DockPanel r && r.Children[0] is TextBlock rTitle)
            {
                lTitle.Text = loop.IsChecked == true ? "마지막 키" : "끝부분";
                rTitle.Text = loop.IsChecked == true ? "반복 경계" : "시작 부분";
            }
        };
        if (portrait == null) info += "   ·   초상 없음";
        var note = new ScrollViewer { MaxHeight = 86, Content = new TextBlock { Text = info, TextWrapping = TextWrapping.Wrap } };
        DockPanel.SetDock(note, Dock.Top);
        DockPanel.SetDock(controls, Dock.Bottom);
        Content = new DockPanel { Margin = new Thickness(16), Children = { note, controls, views } };
        Opened += (_, _) => { clock.Restart(); timer.Start(); };
        Closed += (_, _) => { timer.Stop(); portrait?.Dispose(); };

        ViewportView Create(MotionAsset motion, MotionPlay playback)
        {
            var view = new ViewportView { CleanPreview = true, IsHitTestVisible = false, StageSize = session.StageSize, ComparisonPlay = playback };
            var editor = new MotionEditor(new MotionDocument { Motions = [MotionTransforms.Copy(motion)] });
            var actor = editor.Document.ActiveSceneAsset!.Objects[0];
            actor.Rig = motion.Rig;
            actor.Character = cue?.Character;
            view.SetRig(session.Rig);
            view.SetDepth(session.Depth);
            view.SetFocus(session.Focus);
            view.Bind(editor, motion.Name);
            view.SetPortrait(actor.Id, portrait);
            if (view.TemplateTree is { } template) cue?.Apply(template, actor, session.Depth);
            view.Clock.SetDuration(playback.DurationOf(motion.Duration));
            return view;
        }
    }
}
