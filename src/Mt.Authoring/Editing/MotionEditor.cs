using Ked.Presentation.Core;
using Mt.Authoring.Graph;
using Mt.Authoring.Model;

namespace Mt.Authoring.Editing;

/// <summary>
/// 문서를 바꾸는 유일한 통로.
///
/// 화면들은 서로 이야기하지 않는다 — 전부 여기에 의도를 전달하고 <see cref="Changed"/>를 듣고 다시 그린다.
/// 길이와 키는 변경 값, 구조 편집은 영향받은 자산만 기록한다. 여러 명령은 KeyBatch 또는 AssetBatch로 묶는다.
/// 같은 이력에서 사용자 조작 하나를 한 칸으로 다룬다.
///
/// 명령은 모델을 고치되 **규칙을 강제하지 않는다** — 키를 길이 밖에 두거나 relative 첫 키를 0 아닌 값으로 두는 것은
/// 편집 중 자연스러운 중간 상태다. 어긋남은 <c>MotionValidator</c>가 계속 알리고, 내보내기만 막는다.
/// 단 하나, 키 목록의 시각 오름차순은 편집기가 지킨다(그래프가 그것을 전제한다).
/// </summary>
public sealed partial class MotionEditor : IGraphValueHistory
{
    private const int MaxHistory = 200;

    public MotionEditor(MotionDocument document)
    {
        Document = document ?? throw new ArgumentNullException(nameof(document));
        Document.EnsureDefaultScene();
    }

    public MotionDocument Document { get; private set; }

    /// <summary>무엇이든 바뀌었을 때. 듣는 쪽은 현재 상태를 다시 읽는다.</summary>
    public event EventHandler<MotionChangedEventArgs>? Changed;

    // ── 그래프가 바라는 것(IGraphEditor) — 키를 고치는 명령은 이 클래스의 것 그대로다 ──────────

    private EventHandler? _graphChanged;

    event EventHandler? IGraphEditor.GraphChanged
    {
        add => _graphChanged += value;
        remove => _graphChanged -= value;
    }

    MotionAsset? IGraphEditor.FindMotion(string name) => Document.Find(name);

    void IGraphEditor.Batch(Action change) => KeyBatch(change);

    /// <summary>실제로 바뀐 횟수. 두 시점의 값이 같으면 그 사이에 아무 일도 없었다.</summary>
    public long Revision { get; private set; }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    // ── 문서 ──────────────────────────────────────────────────────────

    public void SetRigSchemas(string path, string sha256)
        => MutateSettings(() => Document.RigSchemas = new RigSchemasReference { Path = path, Sha256 = sha256 });

    public void SetBaseResolution(string? path)
        => MutateSettings(() => Document.BaseResolution = path is null ? null : new FileReference { Path = path });

    // ── 씬 ────────────────────────────────────────────────────────────

    private SceneAsset RequireScene(string? name)
    {
        Document.EnsureDefaultScene();
        return (name is null ? Document.ActiveSceneAsset : Document.FindScene(name))
            ?? throw new KeyNotFoundException($"씬 '{name}'이 없다.");
    }

    private static SceneObject RequireObject(SceneAsset scene, string id)
        => scene.Find(id) ?? throw new KeyNotFoundException($"씬 '{scene.Name}'에 오브젝트 '{id}'가 없다.");

    private static void RequireObjectId(string id)
    {
        if (!MotionNames.IsValid(id))
        {
            throw new InvalidOperationException($"오브젝트 id는 영문 소문자·숫자·_ 만 쓸 수 있다 ('{id}')");
        }
    }

    private static void RequireLayer(string layer)
    {
        if (!SceneLayers.IsKnown(layer))
        {
            throw new InvalidOperationException($"레이어는 {string.Join("·", SceneLayers.Order)} 중 하나다 ('{layer}')");
        }
    }

    /// <summary>
    /// 오브젝트(리그 인스턴스)를 더한다. id는 [a-z0-9_]+이고 씬 안에서 하나뿐이어야 한다. stage는 stage00·stage01·stage02.
    /// </summary>
    public SceneObject AddSceneObject(string? sceneName, string id, string rig, string layer = SceneLayers.Mid, string stage = SceneObject.DefaultStage)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(rig);
        SceneAsset scene = RequireScene(sceneName);
        RequireObjectId(id);

        if (rig.Length == 0)
        {
            throw new InvalidOperationException("리그 없는 오브젝트는 만들 수 없다 — rigKind를 준다.");
        }

        if (!StageNodes.IsKnownStage(stage))
        {
            throw new InvalidOperationException($"무대는 {string.Join("·", StageNodes.Stages)} 중 하나다 ('{stage}')");
        }

        if (scene.Find(id) is not null)
        {
            throw new InvalidOperationException($"오브젝트 '{id}'가 이미 있다.");
        }

        RequireLayer(layer);

        var o = new SceneObject { Id = id, Rig = rig, Layer = layer, Stage = stage };
        Mutate(MotionChangeKind.Scene, scene, () => scene.Objects.Add(o));
        return o;
    }

    /// <summary>오브젝트를 지운다(유니티 Delete).</summary>
    public void RemoveSceneObject(string? sceneName, string id)
    {
        SceneAsset scene = RequireScene(sceneName);
        SceneObject o = RequireObject(scene, id);

        Mutate(MotionChangeKind.Scene, scene, () => scene.Objects.Remove(o));
    }

    /// <summary>이름(id) 바꾸기.</summary>
    public void RenameSceneObject(string? sceneName, string id, string newId)
    {
        ArgumentNullException.ThrowIfNull(newId);
        SceneAsset scene = RequireScene(sceneName);
        SceneObject o = RequireObject(scene, id);

        if (string.Equals(id, newId, StringComparison.Ordinal))
        {
            return;
        }

        RequireObjectId(newId);

        if (scene.Find(newId) is not null)
        {
            throw new InvalidOperationException($"오브젝트 '{newId}'가 이미 있다.");
        }

        // 이 오브젝트에 묶인 클립 배역도 같은 칸에서 따라온다 — 이름만 바꿨는데 묶임이 끊기지 않게.
        Mutate(MotionChangeKind.Scene, scene, () =>
        {
            o.Id = newId;
            RetargetClipObjects(scene, id, newId);
        });
    }

    /// <summary>
    /// 복제(유니티 Ctrl+D). 새 id는 끝 숫자를 올린 것(s1 → s2, 없으면 s1_2). 원본 바로 뒤에 들어간다. 새 오브젝트를 돌려준다.
    /// </summary>
    public SceneObject DuplicateSceneObject(string? sceneName, string id)
    {
        SceneAsset scene = RequireScene(sceneName);
        SceneObject source = RequireObject(scene, id);
        var copy = new SceneObject
        {
            Id = NextObjectId(id, scene.Objects.Select(o => o.Id).ToList()),
            Rig = source.Rig,
            Stage = source.Stage,
            Layer = source.Layer,
            PositionX = source.PositionX,
            PositionY = source.PositionY,
            RotationZ = source.RotationZ,
            Character = source.Character,
            Portrait = source.Portrait,
            Visible = source.Visible,
            Place = source.Place,
            PlaceFocus = source.PlaceFocus,
        };

        int at = scene.Objects.IndexOf(source) + 1;
        Mutate(MotionChangeKind.Scene, scene, () => scene.Objects.Insert(at, copy));
        return copy;
    }

    /// <summary>비어 있는 다음 id — 끝 숫자를 올린다(c1 → c2 → c3…), 숫자가 없으면 _2, _3….</summary>
    public static string NextObjectId(string id, ICollection<string> taken)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(taken);
        int digits = 0;

        while (digits < id.Length && char.IsAsciiDigit(id[id.Length - 1 - digits]))
        {
            digits++;
        }

        string stem;
        int n;

        if (digits > 0 && digits < id.Length && int.TryParse(id[(id.Length - digits)..], out n))
        {
            stem = id[..(id.Length - digits)];
        }
        else
        {
            stem = id + "_";
            n = 1;
        }

        string candidate;

        do
        {
            n++;
            candidate = stem + n;
        }
        while (taken.Contains(candidate));

        return candidate;
    }

    /// <summary>배치(위치·회전) — 마야 채널 박스의 Translate/Rotate. 모션 키가 아니다.</summary>
    public void SetObjectPlacement(string? sceneName, string id, float x, float y, float rotationZ)
    {
        SceneAsset scene = RequireScene(sceneName);
        SceneObject o = RequireObject(scene, id);

        if (o.PositionX == x && o.PositionY == y && o.RotationZ == rotationZ)
        {
            return;
        }

        Mutate(MotionChangeKind.Scene, scene, () =>
        {
            o.PositionX = x;
            o.PositionY = y;
            o.RotationZ = rotationZ;
        });
    }

    /// <summary>배역 키 — 기준점 표의 그 배역 값을 쓴다. 빈 글·null이면 지운다(표의 기본값). 앞뒤 빈칸은 버린다.</summary>
    public void SetObjectCharacter(string? sceneName, string id, string? character)
    {
        SceneAsset scene = RequireScene(sceneName);
        SceneObject o = RequireObject(scene, id);
        string? key = string.IsNullOrWhiteSpace(character) ? null : character.Trim();

        if (o.Character != key)
        {
            Mutate(MotionChangeKind.Scene, scene, () => o.Character = key);
        }
    }

    /// <summary>레이어(far · back · mid · front · close).</summary>
    public void SetObjectLayer(string? sceneName, string id, string layer)
    {
        RequireLayer(layer);
        SceneAsset scene = RequireScene(sceneName);
        SceneObject o = RequireObject(scene, id);

        if (o.Layer != layer)
        {
            Mutate(MotionChangeKind.Scene, scene, () => o.Layer = layer);
        }
    }

    public void SetObjectVisible(string? sceneName, string id, bool visible)
    {
        SceneAsset scene = RequireScene(sceneName);
        SceneObject o = RequireObject(scene, id);

        if (o.Visible != visible)
        {
            Mutate(MotionChangeKind.Scene, scene, () => o.Visible = visible);
        }
    }

    /// <summary>카메라(샷) — 보기 전용. zoom 1당 배율 0.05, pan은 리그 공간 px(코어 ShotIntentState).</summary>
    public void SetCamera(string? sceneName, float zoom, float panX, float panY)
    {
        SceneAsset scene = RequireScene(sceneName);
        CameraSettings camera = scene.Camera;

        if (camera.Zoom == zoom && camera.PanX == panX && camera.PanY == panY)
        {
            return;
        }

        Mutate(MotionChangeKind.Scene, scene, () =>
        {
            camera.Zoom = zoom;
            camera.PanX = panX;
            camera.PanY = panY;
        });
    }

    /// <summary>무대(stage00…).</summary>
    public void SetObjectStage(string? sceneName, string id, string stage)
    {
        if (!StageNodes.IsKnownStage(stage))
        {
            throw new InvalidOperationException($"무대는 {string.Join("·", StageNodes.Stages)} 중 하나다 ('{stage}')");
        }

        SceneAsset scene = RequireScene(sceneName);
        SceneObject o = RequireObject(scene, id);

        if (o.Stage != stage)
        {
            Mutate(MotionChangeKind.Scene, scene, () => o.Stage = stage);
        }
    }

    /// <summary>자리(place) — 화면 지점 × focus 프리셋. screenPoint가 null이면 place 없음. 이름은 코어 어휘여야 한다.</summary>
    public void SetObjectPlace(string? sceneName, string id, string? screenPoint, string? focusPreset = null)
    {
        SceneAsset scene = RequireScene(sceneName);
        SceneObject o = RequireObject(scene, id);
        string? point = string.IsNullOrWhiteSpace(screenPoint) ? null : screenPoint.Trim();
        string? focus = string.IsNullOrWhiteSpace(focusPreset) || focusPreset.Trim() == SceneObject.DefaultPlaceFocus ? null : focusPreset.Trim();

        if (point is not null && !Preview.ScenePreview.ScreenPoints.Contains(point))
        {
            throw new InvalidOperationException($"화면 지점은 {string.Join("·", Preview.ScenePreview.ScreenPoints)} 중 하나다 ('{point}')");
        }

        if (focus is not null && !Preview.ScenePreview.FocusPresets.Contains(focus))
        {
            throw new InvalidOperationException($"focus 프리셋은 {string.Join("·", Preview.ScenePreview.FocusPresets)} 중 하나다 ('{focus}')");
        }

        if (o.Place != point || o.PlaceFocus != focus)
        {
            Mutate(MotionChangeKind.Scene, scene, () =>
            {
                o.Place = point;
                o.PlaceFocus = focus;
            });
        }
    }

    // ── 씬 목록 ───────────────────────────────────────────────────────

    /// <summary>미리보기 초상(문서 기준 상대 경로). null이면 자리표시.</summary>
    public void SetObjectPortrait(string? sceneName, string id, string? path)
    {
        SceneAsset scene = RequireScene(sceneName);
        SceneObject o = RequireObject(scene, id);

        if (o.Portrait != path)
        {
            Mutate(MotionChangeKind.Scene, scene, () => o.Portrait = path);
        }
    }

    // ── 모션 ──────────────────────────────────────────────────────────

    public MotionAsset AddMotion(
        string name,
        string rig,
        float duration,
        MotionEnd end = MotionEnd.Restore,
        MotionChannelMode previewMode = MotionChannelMode.Relative)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(rig);

        if (!MotionNames.IsValid(name))
        {
            throw new InvalidOperationException(MotionNames.RuleMessage(name));
        }

        if (Document.Find(name) is not null)
        {
            throw new InvalidOperationException($"모션 '{name}'이 이미 있다 — 이름은 하나뿐이어야 한다.");
        }

        var motion = new MotionAsset { Name = name, Rig = rig, Duration = duration, End = end, PreviewMode = previewMode };
        Mutate(MotionChangeKind.Structure, motion, () => Document.Motions.Add(motion));
        return motion;
    }

    public void RemoveMotion(string name)
    {
        MotionAsset motion = RequireExported(name);
        Mutate(MotionChangeKind.Structure, motion, () => Document.Motions.Remove(motion));
    }

    public void RenameMotion(string name, string newName)
    {
        ArgumentNullException.ThrowIfNull(newName);
        MotionAsset motion = RequireExported(name);

        if (string.Equals(name, newName, StringComparison.Ordinal))
        {
            return;
        }

        if (!MotionNames.IsValid(newName))
        {
            throw new InvalidOperationException(MotionNames.RuleMessage(newName));
        }

        if (Document.Find(newName) is not null)
        {
            throw new InvalidOperationException($"모션 '{newName}'이 이미 있다.");
        }

        // 이 모션을 쓰는 클립 블록의 참조도 같은 칸에서 따라온다.
        MutateHeader(motion, () =>
        {
            motion.Name = newName;
            RetargetClipMotions(name, newName);
        });
    }

    /// <summary>
    /// 길이를 바꾼다. 키는 옮기지 않는다 — "끝 키를 길이로 옮기기"는 따로 있는 돕는 손이고,
    /// 어긋난 동안은 검증이 알린다.
    /// </summary>
    public void SetDuration(string name, float seconds)
    {
        MotionAsset motion = Require(name);
        if (_edit is not null) Mutate(MotionChangeKind.Metadata, motion, () => motion.Duration = seconds);
        else ChangeDuration(motion, seconds);
    }

    public void SetEnd(string name, MotionEnd end)
    {
        MotionAsset motion = Require(name);
        MutateHeader(motion, () => motion.End = end);
    }

    /// <summary>뷰포트의 렌즈(relative/absolute) — 키 값은 그대로이고 산출물에도 안 나간다(mode는 motion 커맨드가 정한다).</summary>
    public void SetPreviewMode(string name, MotionChannelMode mode)
    {
        MotionAsset motion = Require(name);

        if (motion.PreviewMode == mode)
        {
            return;
        }

        if (_edit?.Keys is { } keys)
        {
            keys.Track(motion);
            motion.PreviewMode = mode;
        }
        else MutateHeader(motion, () => motion.PreviewMode = mode);
    }

    // ── 채널 ──────────────────────────────────────────────────────────

    public ChannelAsset AddChannel(string name, string node, ChannelKind kind)
    {
        ArgumentNullException.ThrowIfNull(node);
        MotionAsset motion = Require(name);

        if (motion.FindChannel(node, kind) is not null)
        {
            throw new InvalidOperationException($"모션 '{name}'에 채널 {node}/{kind}가 이미 있다 — 같은 노드·종류는 하나뿐이다.");
        }

        var channel = new ChannelAsset { Node = node, Kind = kind };
        MutateChannel(motion, channel, () => motion.Channels.Add(channel));
        return channel;
    }

    /// <summary>
    /// 채널 일부를 새 모션으로 떼어 낸다(한 번의 되돌리기) — 자리·깊이 컨트롤러(absolute)와 연기(relative)가 한 모션에 섞였을 때
    /// 두 클립·두 커맨드로 나누는 길(motions/2: mode는 커맨드 인자 하나). 새 모션은 길이·끝·리그가 같고 재생 기준(relative/absolute)만 준 것.
    /// 옮길 채널이 없거나 전부면 아무것도 안 하고 null.
    /// </summary>
    public MotionAsset? SplitMotion(string name, string newName, Func<ChannelAsset, bool> moveToNew, MotionChannelMode newPreviewMode)
    {
        ArgumentNullException.ThrowIfNull(moveToNew);
        MotionAsset motion = RequireExported(name);

        if (!MotionNames.IsValid(newName))
        {
            throw new InvalidOperationException(MotionNames.RuleMessage(newName));
        }

        if (Document.Find(newName) is not null)
        {
            throw new InvalidOperationException($"모션 '{newName}'이 이미 있다 — 이름은 하나뿐이어야 한다.");
        }

        List<ChannelAsset> moving = motion.Channels.Where(c => moveToNew(MotionTransforms.CopyChannel(c))).ToList();

        if (moving.Count == 0 || moving.Count == motion.Channels.Count)
        {
            return null;
        }

        var created = new MotionAsset { Name = newName, Rig = motion.Rig, Duration = motion.Duration, End = motion.End, PreviewMode = newPreviewMode };

        Mutate(MotionChangeKind.Structure, motion, () =>
        {
            TrackAsset(created);
            foreach (ChannelAsset channel in moving)
            {
                motion.Channels.Remove(channel);
                created.Channels.Add(channel);
            }

            Document.Motions.Insert(Document.Motions.IndexOf(motion) + 1, created);
        });

        return created;
    }

    public void RemoveChannel(string name, string node, ChannelKind kind)
    {
        MotionAsset motion = Require(name);
        ChannelAsset channel = RequireChannel(motion, node, kind);
        MutateChannel(motion, channel, () => motion.Channels.Remove(channel));
    }

    // ── 키 ────────────────────────────────────────────────────────────

    /// <summary>성분의 키 목록을 통째로 바꾼다. 빈 목록은 "성분 없음". 시각 오름차순으로 정렬해 둔다.</summary>
    public void SetKeys(string name, string node, ChannelKind kind, Axis axis, IEnumerable<KeyAsset> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        MotionAsset motion = Require(name);
        ChannelAsset channel = RequireChannel(motion, node, kind);

        ComponentCurve? curve = MotionKeyEdits.Normalize(keys);

        ChangeCurve(motion, channel, axis, curve);
    }

    /// <summary>
    /// 여러 성분의 키 목록을 한 번에 바꾼다 — 드래그 한 번이 여러 커브를 건드려도 되돌리기는 하나다.
    /// 빈 목록은 "성분 없음". 가리킨 채널이 없으면 아무것도 바꾸지 않고 예외다.
    /// </summary>
    public void SetKeysMany(string name, IEnumerable<(CurveRef Curve, IEnumerable<KeyAsset> Keys)> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        var list = edits as IReadOnlyList<(CurveRef Curve, IEnumerable<KeyAsset> Keys)> ?? edits.ToList();
        if (list.Count == 1)
        {
            var (curve, keys) = list[0];
            SetKeys(name, curve.Node, curve.Kind, curve.Axis, keys);
            return;
        }

        var motion = Require(name);
        if (MotionKeyEdits.SetKeysMany(motion, list) is { } change)
        {
            EditCurves(motion, list.Select(edit => edit.Curve), change);
        }
    }

    /// <summary>키들의 탄젠트 모드를 바꾼다. free가 아니면 탄젠트가 바로 다시 계산된다.</summary>
    public void SetTangentMode(string name, IEnumerable<KeyRef> keys, TangentMode mode)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var motion = Require(name);
        var list = keys.ToList();
        if (MotionKeyEdits.SetTangentMode(motion, list, mode) is { } change)
        {
            EditCurves(motion, list.Select(key => key.Curve), change);
        }
    }

    /// <summary>in·out 탄젠트를 따로 놀게(끊기) 하거나 다시 붙인다. 붙이면 out이 in을 따른다. 모드는 free가 된다.</summary>
    public void SetBroken(string name, IEnumerable<KeyRef> keys, bool broken)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var motion = Require(name);
        var list = keys.ToList();
        if (MotionKeyEdits.SetBroken(motion, list, broken) is { } change)
        {
            EditCurves(motion, list.Select(key => key.Curve), change);
        }
    }

    /// <summary>핸들을 끈 결과. 모드는 free가 된다. 끊기지 않은 키는 양쪽이 같이 돈다 — 호출부가 같은 값을 넣는다.</summary>
    public void SetTangents(string name, KeyRef key, float inTangent, float outTangent)
    {
        var motion = Require(name);
        EditCurves(motion, [key.Curve], MotionKeyEdits.SetTangents(motion, key, inTangent, outTangent));
    }

    /// <summary>
    /// 포즈를 키로(Set Key·Auto Key). 채널이 없으면 모션 기본 mode로 만들고, 성분이 없으면 만들고, 같은 시각의 키는 바꾼다 —
    /// 전부 **한 번의 조작**이다. 돌려주는 것은 생긴 키들이다.
    /// </summary>
    public List<KeyRef> KeyComponents(
        string name, string node, ChannelKind kind, float time, IReadOnlyList<(Axis Axis, float Value)> values, TangentMode tangent)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(values);
        return KeyPose(name, time, [(node, kind, values)], tangent);
    }

    /// <summary>
    /// 포즈 하나를 여러 채널에 한 번의 조작으로 키 — 마야 "포즈 들고 스크럽 뒤 S". 없는 채널·성분은 만든다.
    /// </summary>
    public List<KeyRef> KeyPose(
        string name, float time, IEnumerable<(string Node, ChannelKind Kind, IReadOnlyList<(Axis Axis, float Value)> Values)> items, TangentMode tangent)
    {
        ArgumentNullException.ThrowIfNull(items);
        MotionAsset motion = Require(name);
        var list = items.Where(i => i.Values.Count > 0).ToList();
        var result = new List<KeyRef>();

        if (list.Count == 0)
        {
            return result;
        }

        KeyBatch(() =>
        {
            foreach ((string node, ChannelKind kind, IReadOnlyList<(Axis Axis, float Value)> values) in list)
            {
                foreach (var (axis, _) in values) TrackCurve(motion, new CurveRef(node, kind, axis));
                ChannelAsset? channel = motion.FindChannel(node, kind);

                if (channel is null)
                {
                    channel = new ChannelAsset { Node = node, Kind = kind };
                    motion.Channels.Add(channel);
                }

                foreach ((Axis axis, float value) in values)
                {
                    ComponentCurve curve = channel.Get(axis) ?? new ComponentCurve();
                    curve.Keys.RemoveAll(k => Math.Abs(k.T - time) <= MotionRules.Tolerance);
                    curve.Keys.Add(new KeyAsset { T = time, V = value, Tangent = tangent });
                    curve.Keys.Sort((a, b) => a.T.CompareTo(b.T));
                    TangentMath.Recompute(curve.Keys);
                    channel.Set(axis, curve);
                    result.Add(new KeyRef(new CurveRef(node, kind, axis), KeyOps.IndexAt(curve.Keys, time)));
                }
            }
        });

        return result;
    }

    /// <summary>선택 키의 값을 바꾼다(한 번의 조작). 시각은 그대로라 선택이 그대로 유효하다.</summary>
    public void SetKeyValues(string name, IEnumerable<KeyRef> keys, Func<KeyAsset, float> map)
    {
        ArgumentNullException.ThrowIfNull(keys);
        MotionAsset motion = Require(name);
        SetKeysMany(name, KeyOps.MapValues(motion, keys.ToList(), map));
    }

    /// <summary>
    /// 클립보드를 현재 시각에 붙인다(merge — 같은 시각의 키는 바뀐다). 채널·성분이 없으면 모션 기본 mode로 만든다. 한 번의 조작.
    /// 돌려주는 것은 붙은 키들이다.
    /// targets를 주면 복사한 커브 대신 그 커브들에 붙인다(마야 paste to selected channels): 복사한 커브가 하나면 모든 대상에,
    /// 여럿이면 순서대로 짝지어(남는 쪽은 버린다). 그래서 scale X의 키를 복사해 scale Y에 붙일 수 있다.
    /// </summary>
    public List<KeyRef> PasteKeys(string name, KeyClipboard clipboard, float atTime, Func<float, float>? snap = null, IReadOnlyList<CurveRef>? targets = null)
    {
        var result = new List<KeyRef>();

        var motion = Require(name);
        if (MotionKeyEdits.PasteKeys(motion, clipboard, atTime, snap, targets, result,
            curve => TrackCurve(motion, curve)) is { } change)
            KeyBatch(change);

        return result;
    }

    /// <summary>선택 키를 delta초 옮긴다(한 번의 조작). 돌려주는 것은 옮긴 뒤의 (커브, 시각) — 선택을 다시 푸는 데 쓴다.</summary>
    public List<(CurveRef Curve, float T)> MoveKeys(string name, IEnumerable<KeyRef> keys, float deltaSeconds, Func<float, float>? snap = null)
    {
        ArgumentNullException.ThrowIfNull(keys);
        MotionAsset motion = Require(name);
        List<KeyRef> list = keys.ToList();
        var edits = KeyOps.Move(motion, list, deltaSeconds, snap);
        if (edits.Count == 0) return [];
        var result = KeyOps.ResultingTimes(motion, list, t => t + deltaSeconds, snap);
        SetKeysMany(name, edits);
        return result;
    }

    /// <summary>pivot 기준으로 선택 키의 시각을 factor배(한 번의 조작).</summary>
    public List<(CurveRef Curve, float T)> ScaleKeys(string name, IEnumerable<KeyRef> keys, float pivotSeconds, float factor, Func<float, float>? snap = null)
    {
        ArgumentNullException.ThrowIfNull(keys);
        MotionAsset motion = Require(name);
        List<KeyRef> list = keys.ToList();
        var edits = KeyOps.Scale(motion, list, pivotSeconds, factor, snap);
        if (edits.Count == 0) return [];
        var result = KeyOps.ResultingTimes(motion, list, t => pivotSeconds + (t - pivotSeconds) * factor, snap);
        SetKeysMany(name, edits);
        return result;
    }

    /// <summary>선택 키의 사본을 offset초 자리에 둔다(한 번의 조작). 돌려주는 것은 사본의 (커브, 시각).</summary>
    public List<(CurveRef Curve, float T)> DuplicateKeys(string name, IEnumerable<KeyRef> keys, float offsetSeconds, Func<float, float>? snap = null)
    {
        ArgumentNullException.ThrowIfNull(keys);
        MotionAsset motion = Require(name);
        List<KeyRef> list = keys.ToList();
        var edits = KeyOps.Duplicate(motion, list, offsetSeconds, snap);
        if (edits.Count == 0) return [];
        var result = KeyOps.ResultingTimes(motion, list, t => t + offsetSeconds, snap);
        SetKeysMany(name, edits);
        return result;
    }

    /// <summary>마야 Add/Remove Inbetween — <paramref name="atSeconds"/> 뒤의 키를 전부 민다(한 번의 조작). 바뀐 것이 없으면 false.</summary>
    public bool ShiftKeysAfter(string name, float atSeconds, float deltaSeconds, CurveFlags? flags = null)
    {
        MotionAsset motion = Require(name);
        var edits = TimeSliderOps.Inbetween(motion, atSeconds, deltaSeconds, flags);

        if (edits.Count == 0)
        {
            return false;
        }

        SetKeysMany(name, edits);
        return true;
    }

    /// <summary>마야 타임 슬라이더 Clear Key — 그 시각의 키를 모든 커브에서 지운다(한 번의 조작). 없으면 false.</summary>
    public bool RemoveKeysAt(string name, double seconds)
    {
        MotionAsset motion = Require(name);
        List<KeyRef> keys = TimeSliderOps.KeysAt(motion, seconds);

        if (keys.Count == 0)
        {
            return false;
        }

        RemoveKeys(name, keys);
        return true;
    }

    /// <summary>키들을 지운다. 성분이 비면 "성분 없음"이 된다. 한 번의 조작이다.</summary>
    public void RemoveKeys(string name, IEnumerable<KeyRef> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        List<(CurveRef, IEnumerable<KeyAsset>)> edits = MotionKeyEdits.WithoutKeys(Require(name), keys);

        if (edits.Count > 0)
        {
            SetKeysMany(name, edits);
        }
    }

    /// <summary>키를 더한다. 같은 시각(허용 오차 안)에 키가 있으면 그 키를 대신한다 — 한 시각에 키는 하나다.</summary>
    public KeyAsset AddKey(string name, string node, ChannelKind kind, Axis axis, KeyAsset key)
    {
        ArgumentNullException.ThrowIfNull(key);
        MotionAsset motion = Require(name);
        ChannelAsset channel = RequireChannel(motion, node, kind);
        KeyAsset copy = MotionKeyEdits.Clone(key);

        KeyBatch(() =>
        {
            TrackCurve(motion, new CurveRef(node, kind, axis));
            ComponentCurve curve = channel.Get(axis) ?? new ComponentCurve();
            curve.Keys.RemoveAll(k => Math.Abs(k.T - copy.T) <= MotionRules.Tolerance);
            curve.Keys.Add(copy);
            curve.Keys.Sort((a, b) => a.T.CompareTo(b.T));
            TangentMath.Recompute(curve.Keys);
            channel.Set(axis, curve);
        });

        return MotionKeyEdits.Clone(copy);
    }

    /// <summary>키 하나의 값을 바꾼다. 시각이 바뀌면 다시 정렬하므로 index는 호출 뒤 유효하지 않을 수 있다.</summary>
    public void UpdateKey(string name, string node, ChannelKind kind, Axis axis, int index, KeyAsset value)
    {
        ArgumentNullException.ThrowIfNull(value);
        MotionAsset motion = Require(name);
        ChannelAsset channel = RequireChannel(motion, node, kind);
        ComponentCurve curve = RequireCurve(channel, axis, index);
        KeyAsset copy = MotionKeyEdits.Clone(value);

        var changed = new ComponentCurve { Keys = curve.Keys.Select(MotionKeyEdits.Clone).ToList() };
        changed.Keys[index] = copy;
        changed.Keys.Sort((a, b) => a.T.CompareTo(b.T));
        TangentMath.Recompute(changed.Keys);
        ChangeCurve(motion, channel, axis, changed);
    }

    // ── 가져오기 ──────────────────────────────────────────────────────

    /// <summary>
    /// <c>motions/1</c> 클립들을 저작본으로 올린다(탄젠트는 free). 이름이 겹치면 <paramref name="replace"/>가
    /// 참일 때만 바꿔 넣고, 아니면 건너뛴다. 돌려주는 것은 들어온 이름들이다.
    /// </summary>
    public IReadOnlyList<string> ImportClips(IEnumerable<MotionClip> clips, bool replace)
    {
        ArgumentNullException.ThrowIfNull(clips);

        var incoming = clips.Select(MotionAssetCodec.FromClip).ToList();
        var imported = new List<string>();
        var plan = new List<(int Index, MotionAsset Asset)>();

        foreach (MotionAsset asset in incoming)
        {
            int existing = Document.Motions.FindIndex(m => string.Equals(m.Name, asset.Name, StringComparison.Ordinal));

            if (existing < 0 || replace)
            {
                plan.Add((existing, asset));
                imported.Add(asset.Name);
            }
        }

        // 바뀔 것이 없으면 조작도 없다 — Revision과 되돌리기 기록에 빈 항목을 남기지 않는다.
        if (plan.Count == 0)
        {
            return imported;
        }

        AssetBatch(MotionChangeKind.Structure, () =>
        {
            foreach ((int index, MotionAsset asset) in plan)
            {
                TrackAsset(asset);
                if (index >= 0) TrackAsset(Document.Motions[index]);
                if (index < 0)
                {
                    Document.Motions.Add(asset);
                }
                else
                {
                    Document.Motions[index] = asset;
                }
            }
        });

        return imported;
    }

    /// <summary>
    /// 사이 포즈(트윈머신) — <paramref name="time"/>에, 그 앞의 키와 뒤의 키 사이 <paramref name="bias"/>(0 = 앞 키 · 1 = 뒤 키,
    /// 0 아래 · 1 위는 오버슈트)의 값으로 키를 놓는다. 그 시각에 키가 있으면 값만 바꾼다. 앞이나 뒤에 키가 없는 곡선은 건너뛴다.
    /// 그림 바꾸기는 계단 값이라 건드리지 않는다. 한 칸.
    /// </summary>
    /// <param name="tangent">새로 놓는 키의 탄젠트. 앞 키가 계단이면 새 키도 계단이다(스텝으로 포즈를 잡는 중).</param>
    /// <returns>키가 놓인(값이 바뀐) 곡선들.</returns>
    public List<CurveRef> TweenKeys(string name, IEnumerable<CurveRef> curves, float time, double bias, TangentMode tangent)
    {
        ArgumentNullException.ThrowIfNull(curves);
        MotionAsset motion = Require(name);
        var done = new List<CurveRef>();

        KeyBatch(() =>
        {
            foreach (CurveRef curveRef in curves.Distinct())
            {
                if (curveRef.Kind == ChannelKind.Image || curveRef.Resolve(motion) is not { } curve
                    || !TweenMath.TryValue(curve.Keys, time, bias, out float value, out KeyAsset? before))
                {
                    continue;
                }

                TrackCurve(motion, curveRef);
                int index = KeyOps.IndexAt(curve.Keys, time);
                if (index >= 0)
                {
                    curve.Keys[index].V = value;
                }
                else
                {
                    curve.Keys.Add(new KeyAsset { T = time, V = value, Tangent = before!.Tangent == TangentMode.Step ? TangentMode.Step : tangent });
                    curve.Keys.Sort((a, b) => a.T.CompareTo(b.T));
                }

                TangentMath.Recompute(curve.Keys);
                done.Add(curveRef);
            }
        });

        return done;
    }

    /// <summary>
    /// 그림 채널(<see cref="ChannelKinds.IsAlwaysStepped"/>)의 키는 언제나 계단이다 — 어느 길로 키를 넣었든 조작 안에서 바로잡는다(같은 칸).
    /// 키를 넣는 길마다 따로 지키지 않고 여기 한 곳에서 본다.
    /// </summary>
    private void StepAlwaysSteppedChannels()
    {
        foreach (var motion in Document.AllMotions) StepAlwaysSteppedChannels(motion);
    }

    private static void StepAlwaysSteppedChannels(MotionAsset motion)
    {
        foreach (var channel in motion.Channels)
        {
            if (!ChannelKinds.IsAlwaysStepped(channel.Kind)) continue;
            if (channel.X is { } x) EnforceStepped(channel.Kind, x);
            if (channel.Y is { } y) EnforceStepped(channel.Kind, y);
            if (channel.Z is { } z) EnforceStepped(channel.Kind, z);
        }
    }

    private static void EnforceStepped(ChannelKind kind, ComponentCurve curve)
    {
        if (!ChannelKinds.IsAlwaysStepped(kind) || curve.Keys.All(k => k.Tangent == TangentMode.Step)) return;
        foreach (var key in curve.Keys) key.Tangent = TangentMode.Step;
        TangentMath.Recompute(curve.Keys);
    }

    private MotionAsset Require(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Document.Find(name) ?? throw new KeyNotFoundException($"모션 '{name}'이 없다.");
    }

    private static ChannelAsset RequireChannel(MotionAsset motion, string node, ChannelKind kind)
    {
        ArgumentNullException.ThrowIfNull(node);
        return motion.FindChannel(node, kind) ?? throw new KeyNotFoundException($"모션 '{motion.Name}'에 채널 {node}/{kind}가 없다.");
    }

    private static ComponentCurve RequireCurve(ChannelAsset channel, Axis axis, int index)
    {
        ComponentCurve curve = channel.Get(axis) ?? throw new KeyNotFoundException($"채널 {channel.Node}/{channel.Kind}에 {axis} 성분이 없다.");

        if (index < 0 || index >= curve.Keys.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"키가 {curve.Keys.Count}개다.");
        }

        return curve;
    }

    // 호출자의 객체를 문서에 꽂지 않는다 — 문서 밖에서 고치면 되돌리기 스냅샷이 거짓이 된다.
}

public enum MotionChangeKind
{
    /// <summary>모션·채널이 생기거나 사라졌다. 목록을 다시 만든다.</summary>
    Structure,

    /// <summary>이름·길이·end·mode·메모. 목록은 그대로, 글자만 다시 쓴다.</summary>
    Metadata,

    /// <summary>씬·오브젝트·배치가 바뀌었다. 뷰포트가 무대를 다시 세운다.</summary>
    Scene,

    /// <summary>키 값. 그래프·뷰포트만 다시 그린다.</summary>
    Keys,

    /// <summary>리그 덤프·기준 해상도·미리보기 설정.</summary>
    Document,

    /// <summary>연출 클립 — 클립·배역·트랙·블록(<c>PLAN-clip.md</c>). 모션의 키는 그대로다.</summary>
    Clip,

    /// <summary>이모지 — 구성(오프셋 · 리그 · 그림 · 기본 자리) · 구간 · 잇기(<c>PLAN-emoji.md</c>). 타임라인의 키는 <see cref="Keys"/>다.</summary>
    Emoji,
}

public sealed class MotionChangedEventArgs : GraphChangeEventArgs
{
    public MotionChangedEventArgs(MotionChangeKind kind, IReadOnlyList<CurveUpdate>? updates = null) : base(updates)
    {
        Kind = kind;
    }

    public MotionChangeKind Kind { get; }
}
