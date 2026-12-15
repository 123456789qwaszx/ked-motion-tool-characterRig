using System.Diagnostics;
using Avalonia.Threading;
using Ked.Presentation.Core;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;
using Mt.Authoring.Preview;

namespace Mt.App.Views;

public sealed partial class ViewportView
{
    private readonly PlaybackClock _clock = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _stopwatch = new();

    public event EventHandler? TimeChanged;

    public event EventHandler? PlayStateChanged;

    /// <summary>재생 범위·모드·속도가 바뀌었다.</summary>
    public event EventHandler? RangeChanged;

    public PlaybackClock Clock => _clock;

    public double Time => _clock.Time;

    public bool IsPlaying => _clock.IsPlaying;

    public PlaybackMode Mode
    {
        get => _clock.Mode;
        set
        {
            _clock.Mode = value;
            RangeChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }
    }

    /// <summary>1프레임 단위 재생 — 보이는 시각이 정수 프레임이다. 꺼지면 연속.</summary>
    public bool PlayWholeFrames
    {
        get => _clock.WholeFrames;
        set
        {
            _clock.WholeFrames = value;
            RangeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public double Speed
    {
        get => _clock.Speed;
        set
        {
            _clock.Speed = Math.Clamp(value, 0.05, 8);
            RangeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SetRange(double start, double end)
    {
        _clock.SetRange(start, end);
        RangeChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    public void ResetRange()
    {
        _clock.ResetRange();
        RangeChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    public bool JumpToNextKey() => JumpToKey(forward: true);
    public bool JumpToPreviousKey() => JumpToKey(forward: false);

    private bool JumpToKey(bool forward)
    {
        if (EditMotion is not { } motion) return false;

        var times = _editor!.TimesFor(motion);
        double offset = ClipBlockTimeOffset;
        double local = Time - offset;
        float? key = forward ? KeyTimes.Next(times, local) : KeyTimes.Previous(times, local);
        if (key is null) return false;
        Pause();
        ScrubTo(key.Value + offset);
        return true;
    }

    // 모션은 초, 클립은 무대 시각, 이모지 수명은 등장부터 퇴장까지의 경과 시간이다.
    private void SyncDuration()
    {
        double? duration = EmojiLifeDuration() ?? Motion?.Duration;
        if (duration is null && _editor is not null && ShownClip is { } clip)
            duration = ClipTiming.DurationOf(_editor.Document, clip);
        if (duration is not { } seconds) return;

        _clock.SetDuration(seconds);
        RangeChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Play() => StartPlayback(reverse: false);

    public void PlayBackward() => StartPlayback(reverse: true);

    private void StartPlayback(bool reverse)
    {
        double before = Time;
        if (reverse) _clock.PlayBackward();
        else _clock.Play();

        _stopwatch.Restart();
        _timer.Start();
        // 범위 끝에서 다시 시작할 때는 첫 Tick 전에 시계가 이미 반대쪽으로 이동했다.
        NotifyClockMove(before);
        PlayStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void NotifyClockMove(double before)
    {
        if (Math.Abs(Time - before) > 1e-12) TimeChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Pause()
    {
        _clock.Pause();
        _timer.Stop();
        PlayStateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>처음부터 재생(Alt+`) — 범위 시작으로 간 뒤 재생. 이미 재생 중이면 처음으로 되감는다.</summary>
    public void PlayFromStart()
    {
        Stop();
        Play();
    }

    public void TogglePlay()
    {
        if (_clock.IsPlaying)
        {
            Pause();
        }
        else
        {
            Play();
        }
    }

    private void StopClock()
    {
        _clock.Stop();
        _timer.Stop();
    }

    public void Stop()
    {
        StopClock();
        PlayStateChanged?.Invoke(this, EventArgs.Empty);
        TimeChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    public void ScrubTo(double seconds) => Seek(seconds, keepPose: _holdScrub);

    private void Seek(double seconds, bool keepPose)
    {
        double before = Time;
        _clock.ScrubTo(seconds);
        if (Math.Abs(before - Time) > 1e-12)
        {
            if (!keepPose) DiscardPending();
            TimeChanged?.Invoke(this, EventArgs.Empty);
        }
        InvalidateVisual();
    }

    /// <summary>
    /// 마야 MMB 스크럽 — 지금 보이는 포즈를 든 채 시각만 옮긴다. 처음 부르면 포즈를 들고, 놓을 때 <see cref="EndHoldScrub"/>.
    /// 든 포즈는 S로 키하거나 Esc·보통 스크럽으로 버린다.
    /// </summary>
    public void HoldScrubTo(double seconds)
    {
        if (_held is null)
        {
            _pendingTarget = CurrentTarget();
            _held = CurrentPose();
            _holdScrub = _held is not null;
            PendingChanged?.Invoke(this, EventArgs.Empty);
        }

        if (_held is null)
        {
            ScrubTo(seconds);
            return;
        }

        Pause();
        Seek(seconds, keepPose: true);
    }

    public void EndHoldScrub() => _holdScrub = false;

    /// <summary>시계를 손으로 민다 — 타이머 대신 테스트가 부른다.</summary>
    public void Advance(double seconds)
    {
        if (_clock.Advance(seconds))
        {
            DiscardPending();
            TimeChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }

        if (!_clock.IsPlaying)
        {
            _timer.Stop();
            PlayStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        double elapsed = _stopwatch.Elapsed.TotalSeconds;
        _stopwatch.Restart();
        Advance(elapsed);
    }

    /// <summary>
    /// 클립 안에서 고치는 모션의 키가 **시계의** 어디에 놓였는가 — 타임 슬라이더가 틱으로 보인다. 반복하는 블록은 바퀴마다 다시 나온다.
    /// 고치는 것이 없으면 빈 목록.
    /// </summary>
    public IReadOnlyList<double> ContextKeyTimes()
    {
        if (_editor is null || ContextMotion is not { } entry) return Array.Empty<double>();

        var keys = _editor.TimesFor(entry.Motion);
        var times = new List<double>();
        for (int cycle = 0; cycle < entry.Block.Cycles; cycle++)
        {
            double from = ClipTiming.CycleStart(entry.Block, entry.Motion, cycle);
            foreach (float key in keys) times.Add(from + key);
        }

        return times;
    }

    /// <summary>
    /// 지금 시각이 그 블록의 몇 번째 바퀴인가(반복하는 블록) — 바퀴 번호, 그 바퀴 안의 시각(모션 기준), 블록 안인가.
    /// 바퀴의 끝과 다음 바퀴의 처음이 만나는 자리는 앞 바퀴의 끝으로 본다(마지막 키를 고치는 자리다).
    /// </summary>
    internal (int Cycle, double Local, bool InRange) CycleOf(ClipBlock block, MotionAsset motion)
        => ClipTiming.CycleAt(block, motion, Time);

    private (ClipBlock Block, MotionAsset Motion)? ContextMotion
        => ContextEntry is { } entry && _editor?.Document.Find(entry.Block.Motion) is { } motion
            ? (entry.Block, motion) : null;

    /// <summary>
    /// 클립 시각과 그 블록의 모션 시각의 차 — 블록의 시작 + 지나온 바퀴들. 문맥이 없으면 0.
    /// 셸이 그래프·도프 시트의 현재 시각을 이만큼 어긋나게 맞춘다.
    /// </summary>
    public double ClipBlockTimeOffset
        => ContextMotion is { } c ? ClipTiming.CycleStart(c.Block, c.Motion, CycleOf(c.Block, c.Motion).Cycle) : 0;

    /// <summary>모션 기준 키 시각. 반복 중에는 현재 회차의 시작을 뺀다.</summary>
    internal double EditTime => Time - ClipBlockTimeOffset;

    /// <summary>
    /// 포즈를 키로 바꿀 모션 — 묶인 모션, 또는 클립 안에서 고치는 블록의 모션. 블록은 **지금 시각이 그 블록 안일 때만** 고친다:
    /// 블록 밖에서는 그 모션이 보이지 않아, 잡은 포즈가 어디로 가는지 알 수 없다.
    /// </summary>
    public MotionAsset? EditMotion
        => Motion ?? (ContextMotion is { } c && ContextActor is not null && CycleOf(c.Block, c.Motion).InRange
            ? c.Motion : null);

    private bool _emojiLife;
    private int _emojiHoldCycles = 2;

    /// <summary>수명 보기인가(거짓이면 타임라인 보기). 바꾸면 시계의 길이가 바뀐다.</summary>
    public bool EmojiLife
    {
        get => _emojiLife;
        set => SwitchEmojiClock(value, 0);
    }

    // 그래프나 도프 시트에서 수명 보기를 벗어나면 새 타임라인의 목적지만 알린다.
    internal void ScrubEmojiTimeline(double seconds)
    {
        if (_emojiLife) SwitchEmojiClock(false, seconds);
        else ScrubTo(seconds);
    }

    private void SwitchEmojiClock(bool life, double seconds)
    {
        if (_emojiLife == life) return;
        _emojiLife = life;
        StopClock();
        SyncDuration();
        _clock.ScrubTo(seconds);
        // 같은 초라도 수명과 타임라인이 가리키는 프레임은 다를 수 있다.
        TimeChanged?.Invoke(this, EventArgs.Empty);
        PlayStateChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    /// <summary>수명 보기에서 머묾을 몇 바퀴 돈 뒤 내리는가.</summary>
    public int EmojiHoldCycles
    {
        get => _emojiHoldCycles;
        set
        {
            int cycles = Math.Clamp(value, 1, 20);
            if (_emojiHoldCycles == cycles) return;
            _emojiHoldCycles = cycles;
            SyncDuration();
            if (_emojiLife && ShownEmoji is not null) TimeChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }
    }

    /// <summary>수명 보기의 시계 길이. 이모지를 보지 않거나 타임라인 보기면 null.</summary>
    private double? EmojiLifeDuration()
        => _emojiName is not null && _emojiLife && EmojiSource() is { Definition: { } definition } ? EmojiPreview.LifeSeconds(definition, _emojiHoldCycles) : null;

    /// <summary>
    /// 지금 시각이 타임라인의 어디인가 — 그래프 · 도프 시트가 따라갈 시각. 수명 보기면 지금 클립의 프레임을 그 클립이 잘려 나온 구간의 자리로 되돌린다
    /// (main은 0부터). 퇴장이 끝났거나 이모지를 보지 않으면 null.
    /// </summary>
    public double? EmojiTimelineTime
    {
        get
        {
            if (ShownEmoji is not { } emoji)
            {
                return null;
            }

            if (!_emojiLife)
            {
                return _clock.Time;
            }

            if (EmojiCurrentMoment() is not { Clip: { } clip } moment)
            {
                return null;
            }

            int start = emoji.FindSpan(clip.Name)?.Start ?? 0;
            return EmojiAsset.SecondsOf(start + moment.Frame);
        }
    }

    /// <summary>수명 보기의 지금 순간. 타임라인 보기거나 정의가 없으면 null.</summary>
    public EmojiMoment? EmojiCurrentMoment()
        => _emojiLife && EmojiSource()?.Definition is { } definition ? LifeMoment(definition) : null;

    private EmojiMoment LifeMoment(EmojiDefinition definition)
        => EmojiPreview.Moment(definition, Time, EmojiPreview.OffAt(definition, _emojiHoldCycles));

    private float EmojiTimelineFrame(EmojiAsset emoji)
        => (float)Math.Clamp(Time * EmojiAsset.Fps, 0, emoji.LastFrame);

    /// <summary>키가 놓일 시각 — 지금 시각을 프레임에 붙인 것(타임라인 안으로).</summary>
    private double EmojiKeyTime()
        => ShownEmoji is { } emoji ? TimeSnap.Snap(Math.Clamp(_clock.Time, 0, emoji.Timeline.Duration), 1.0 / EmojiAsset.Fps) : 0;
}
