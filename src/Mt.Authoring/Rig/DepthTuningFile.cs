using System.Text.Json;
using Ked.Presentation.Core;

namespace Mt.Authoring.Rig;

/// <summary>
/// <c>presets/depth.json</c>(ExportedTuning) — 깊이의 유일한 진실인 앵커의 목록((깊이 · 배율 · Y) — 사이는 코어 <see cref="AnchorCurve"/>가 잇는다).
/// 레이어 라벨(far…close)은 코어 <see cref="DepthLevelLabels"/>가 그 곡선 위 눈금으로 바꾼다. 덤프 옆 <c>presets/depth.json</c> 또는 <c>depth.json</c>에서 찾는다.
/// </summary>
public sealed class DepthTuningFile
{
    public const string FileName = "depth.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        IncludeFields = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private DepthTuningFile(DepthLevelTuningDto level)
    {
        Level = level;
    }

    public DepthLevelTuningDto Level { get; }

    public static DepthTuningFile Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Parse(File.ReadAllText(path));
    }

    public static DepthTuningFile Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        DepthTuningFileDto dto = JsonSerializer.Deserialize<DepthTuningFileDto>(json, Options) ?? throw new JsonException("빈 depth.json이다.");
        DepthLevelTuningDto? level = dto.MonoBehaviour;

        if (level is null || !level.TryResolve(DepthLevelLabels.Mid, out _, out _))
        {
            throw new JsonException("depth.json에 깊이의 앵커(anchors)가 없다.");
        }

        return new DepthTuningFile(level);
    }

    /// <summary>덤프 옆 <c>presets/depth.json</c> → <c>depth.json</c> 순으로 찾는다. 없으면 null.</summary>
    public static string? TryFindBeside(string rigSchemasPath)
    {
        string? directory = Path.GetDirectoryName(Path.GetFullPath(rigSchemasPath));

        if (directory is null)
        {
            return null;
        }

        foreach (string candidate in new[] { Path.Combine(directory, "presets", FileName), Path.Combine(directory, FileName) })
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>깊이 컨트롤러 슬라이더의 범위 — 0(far) … 40. close(20) 너머는 끝 앵커의 기울기로 잇는다(코어 AnchorCurve, 런타임과 같다). 소유자(2026-10-28): 더 큰 값까지.</summary>
    public const float MinLevel = DepthLevelLabels.Far;

    public const float MaxLevel = 2f * DepthLevelLabels.Close;

    /// <summary>level → DepthScale(앵커의 곡선, 런타임과 같은 하한). 앵커가 없으면 false.</summary>
    public bool TryScaleOf(float level, out float depthScale) => Level.TryResolve(level, out _, out depthScale);

    /// <summary>
    /// level → (DepthOffset의 Y, DepthScale). 둘 다 level 커브가 낸 값 그대로다 — 런타임 <c>size</c>가 놓는 값
    /// (코어 <see cref="NodeTargets.TrySetDepth"/>)과 같다. 무대를 재서 초점을 붙잡는 일은 하지 않는다.
    /// </summary>
    public bool TryDepthOf(float level, out float depthY, out float depthScale) => Level.TryResolve(level, out depthY, out depthScale);

    /// <summary>
    /// DepthScale → level — 깊이 컨트롤러가 포즈의 배율을 슬라이더 값으로 되돌릴 때. 커브가 단조라는 가정으로
    /// [MinLevel, MaxLevel]을 이분한다. 범위 밖 배율은 끝으로 잘린다.
    /// </summary>
    public bool TryLevelOf(float depthScale, out float level)
    {
        level = DepthLevelLabels.Mid;

        if (!TryScaleOf(MinLevel, out float low) || !TryScaleOf(MaxLevel, out float high))
        {
            return false;
        }

        bool increasing = high >= low;
        float lo = MinLevel;
        float hi = MaxLevel;

        for (int i = 0; i < 48; i++)
        {
            float mid = (lo + hi) * 0.5f;
            TryScaleOf(mid, out float at);

            if ((at < depthScale) == increasing)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        level = (lo + hi) * 0.5f;
        return true;
    }

    /// <summary>레이어 라벨 → (DepthOffset의 Y, DepthScale). 모르는 라벨이거나 커브가 없으면 false.</summary>
    public bool TryResolveLayer(string? layer, out float depthY, out float depthScale)
    {
        depthY = 0f;
        depthScale = 1f;
        return layer is not null && DepthLevelLabels.TryGetLevel(layer, out float level) && Level.TryResolve(level, out depthY, out depthScale);
    }
}
