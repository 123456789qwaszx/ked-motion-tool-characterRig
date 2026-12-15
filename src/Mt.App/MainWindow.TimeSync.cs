using Mt.Authoring.Graph;

namespace Mt.App;

public partial class MainWindow
{
    private bool _syncingTime;

    private void WireTime()
    {
        _graph.CurrentTimeChanged += (_, _) => SynchronizeTime(_graph.CurrentTime);
        _dope.CurrentTimeChanged += (_, _) => SynchronizeTime(_dope.CurrentTime);
        _viewport.TimeChanged += (_, _) => SynchronizeTime();
        _viewport.ClipMuteChanged += (_, _) =>
        {
            if (_viewport.ClipBlockContext is null) return;
            SynchronizeTime();
            _timeSlider.InvalidateVisual();
        };
        _viewport.RangeChanged += (_, _) =>
        {
            RefreshTransport();
            RefreshGuideOptions();
            if (_syncingTime || _viewport.EmojiName is null) return;
            // 구간을 옮기거나 복원하면 같은 수명 시각에도 다른 원본 프레임이 대응한다.
            if (_viewport.EmojiLife) SynchronizeTime(refreshPanels: false);
            else SyncLifeStripTime();
        };
        _viewport.PlayStateChanged += (_, _) =>
        {
            _playButton.Content = _viewport.IsPlaying ? "❚❚" : "▶";
            RefreshViewportHeader();
            _viewport.InvalidateVisual();
        };
        _viewport.ObjectSelected += (_, _) => RefreshViewportHeader();
    }

    // 요청 시각이 있으면 그래프·도프 시트에서 시작한 이동이다. 시계에서 온 알림은 다시 시계를 움직이지 않는다.
    private void SynchronizeTime(double? requested = null, bool refreshPanels = true)
    {
        if (_syncingTime) return;
        _syncingTime = true;
        try
        {
            double time = requested is { } cursor ? SeekFromEditor(cursor) : ReadEditorTime();
            _graph.CurrentTime = time;
            _dope.CurrentTime = time;
            _currentTime.Text = TimeText.Format(_graph.CurrentTime, Display);
            SyncLifeStripTime(_graph.CurrentTime);
        }
        finally
        {
            _syncingTime = false;
        }

        if (!refreshPanels) return;
        RefreshChannelBox();
        RefreshViewportHeader();
    }

    private double ReadEditorTime()
    {
        // 퇴장이 끝나면 대응하는 프레임이 없다. 세 패널 모두 마지막으로 본 프레임에 둔다.
        if (_viewport.EmojiName is not null && _viewport.EmojiLife)
            return _viewport.EmojiTimelineTime ?? _graph.CurrentTime;
        return Math.Max(0, _viewport.EditTime);
    }

    private double SeekFromEditor(double cursor)
    {
        if (_viewport.EmojiName is not null && _viewport.EmojiLife)
        {
            _viewport.ScrubEmojiTimeline(cursor);
            _emojiLifeToggle.IsChecked = false;
        }
        else
        {
            _viewport.ScrubTo(cursor + _viewport.ClipBlockTimeOffset);
        }

        // 반복 경계의 0은 앞 회차의 끝으로 확정한다. 단독 모션은 길이 밖에도 커서를 둘 수 있다.
        return _viewport.ClipName is not null && _viewport.EditMotion is { } motion
            ? Math.Clamp(_viewport.EditTime, 0, motion.Duration) : cursor;
    }

    // 전역 키 명령도 포즈를 찍는 뷰포트와 같은 블록·반복 회차를 쓴다.
    private double? CurrentKeyTime()
    {
        if (_viewport.ClipName is null) return _graph.CurrentTime;
        if (_viewport.EditMotion is { } motion && motion.Name == _graph.MotionName)
            return Math.Clamp(_viewport.EditTime, 0, motion.Duration);

        _session.SetStatus("선택한 클립 블록 안으로 재생 헤드를 옮기세요.");
        return null;
    }
}
