using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mt.Authoring.Model;
using Mt.Authoring.Rig;
using Mt.Authoring.Validation;

namespace Mt.Authoring.Delivery;

/// <summary>
/// 게임 파일의 자리 — 저작본 곁의 <c>&lt;저작본 이름&gt;.game.json</c>. 저작본을 저장하면 여기 적힌 파일을 다시 쓴다
/// (ked-story-tools docs/PLAN.md §2.6 G3 — 고친 것이 곧바로 게임에 닿는다). 경로는 저작본 기준 상대 경로다 — 저장소에 함께 커밋되어
/// 화면 · <c>mt</c> · 다른 컴퓨터가 같은 자리를 쓴다. <c>delivered</c>는 마지막으로 쓴 내용의 지문이다(바깥에서 바뀐 파일을 알아본다).
/// </summary>
public sealed record GameTargets(string? Motions, string? Emojis, string? DeliveredMotions = null, string? DeliveredEmojis = null)
{
    public const string Format = "ked-motion-game/1";
    public const string Extension = ".game.json";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>그 저작본의 자리 파일 — <c>cards.motion-authoring.json</c> → <c>cards.game.json</c>.</summary>
    public static string PathFor(string documentPath)
    {
        ArgumentNullException.ThrowIfNull(documentPath);
        string name = Path.GetFileName(documentPath);
        string stem = name.EndsWith(AuthoringFormat.AuthoringExtension, StringComparison.OrdinalIgnoreCase)
            ? name[..^AuthoringFormat.AuthoringExtension.Length]
            : Path.GetFileNameWithoutExtension(name);

        return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(documentPath)) ?? "", stem + Extension);
    }

    /// <summary>자리 파일을 읽는다. 없으면 null — 게임 파일을 정하지 않은 저작본이다.</summary>
    public static GameTargets? Load(string documentPath)
    {
        string path = PathFor(documentPath);

        if (!File.Exists(path))
        {
            return null;
        }

        JsonNode root = JsonNode.Parse(File.ReadAllText(path)) ?? throw new InvalidDataException($"{path}: 빈 문서다");
        string? format = root["format"]?.GetValue<string>();

        if (format != Format)
        {
            throw new InvalidDataException($"{path}: format '{format}' — '{Format}'이어야 한다");
        }

        return new GameTargets(
            Text(root["motions"]),
            Text(root["emojis"]),
            Text(root["delivered"]?["motions"]),
            Text(root["delivered"]?["emojis"]));
    }

    /// <summary>자리 파일을 쓴다(LF · BOM 없음).</summary>
    public void Save(string documentPath)
    {
        var root = new JsonObject { ["format"] = Format };

        if (Motions is not null)
        {
            root["motions"] = Motions;
        }

        if (Emojis is not null)
        {
            root["emojis"] = Emojis;
        }

        var delivered = new JsonObject();

        if (DeliveredMotions is not null)
        {
            delivered["motions"] = DeliveredMotions;
        }

        if (DeliveredEmojis is not null)
        {
            delivered["emojis"] = DeliveredEmojis;
        }

        if (delivered.Count > 0)
        {
            root["delivered"] = delivered;
        }

        string json = root.ToJsonString(Indented).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        AtomicFile.WriteAllText(PathFor(documentPath), json);
    }

    /// <summary>저작본 기준 상대 경로로 — 자리 파일에 적는 꼴(구분자는 <c>/</c>).</summary>
    public static string RelativeToDocument(string documentPath, string target)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(documentPath)) ?? "";
        return Path.GetRelativePath(directory, Path.GetFullPath(target)).Replace('\\', '/');
    }

    /// <summary>
    /// 게임 파일의 자리를 정해 자리 파일에 적는다 — 화면의 「게임 파일 자리…」와 <c>mt target</c>이 같은 함수를 지난다(2026-12-09 — 런처로 받은 zip에는
    /// <c>mt</c>가 없다). <paramref name="motions"/> · <paramref name="emojis"/>가 null이면 그 자리는 그대로, 빈 글이면 걷는다. 같은 자리를 다시 정하면
    /// 마지막으로 쓴 지문을 지킨다. <paramref name="adoptExisting"/>면 그 자리에 이미 있는 파일을 사람이 덮어도 된다고 확인한 것이다 — 그 파일의 지문을
    /// 마지막으로 쓴 것으로 적어, 다음 저장이 덮는다(<see cref="HasForeignFile"/>).
    /// </summary>
    public static GameTargets Point(string documentPath, string? motions, string? emojis, bool adoptExisting = false)
    {
        ArgumentNullException.ThrowIfNull(documentPath);

        GameTargets before = Load(documentPath) ?? new GameTargets(null, null);
        GameTargets targets = before;

        if (motions is not null)
        {
            (string? recorded, string? delivered) = Repoint(documentPath, before.Motions, before.DeliveredMotions, motions, adoptExisting);
            targets = targets with { Motions = recorded, DeliveredMotions = delivered };
        }

        if (emojis is not null)
        {
            (string? recorded, string? delivered) = Repoint(documentPath, before.Emojis, before.DeliveredEmojis, emojis, adoptExisting);
            targets = targets with { Emojis = recorded, DeliveredEmojis = delivered };
        }

        if (motions is not null || emojis is not null)
        {
            targets.Save(documentPath);
        }

        return targets;
    }

    /// <summary>
    /// 그 자리에 <b>이 툴이 쓴 적 없는 파일</b>이 이미 있는가 — 있으면 정하기 전에 사람이 덮어도 된다고 확인한다(게임의 기본 <c>motions.json</c>처럼 다른
    /// 것이 든 파일을 말없이 덮지 않는다). <paramref name="kind"/>는 <see cref="GameDelivery.MotionsKind"/> · <see cref="GameDelivery.EmojisKind"/>.
    /// </summary>
    public static bool HasForeignFile(string documentPath, string kind, string target)
    {
        ArgumentNullException.ThrowIfNull(documentPath);
        ArgumentNullException.ThrowIfNull(target);

        string full = Path.GetFullPath(target);

        if (!File.Exists(full))
        {
            return false;
        }

        GameTargets? now = Load(documentPath);
        (string? recorded, string? delivered) = kind == GameDelivery.EmojisKind ? (now?.Emojis, now?.DeliveredEmojis) : (now?.Motions, now?.DeliveredMotions);
        bool ours = recorded is not null && Resolve(documentPath, recorded) == full && delivered == GameDelivery.FingerprintOf(full);
        return !ours;
    }

    private static (string? Recorded, string? Delivered) Repoint(string documentPath, string? recorded, string? delivered, string target, bool adoptExisting)
    {
        if (target.Length == 0)
        {
            return (null, null);
        }

        string full = Path.GetFullPath(target);
        bool same = recorded is not null && Resolve(documentPath, recorded) == full;
        string? kept = same ? delivered : null;
        return (RelativeToDocument(documentPath, full), adoptExisting && File.Exists(full) ? GameDelivery.FingerprintOf(full) : kept);
    }

    /// <summary>자리 파일에 적힌 경로를 실제 경로로.</summary>
    public static string Resolve(string documentPath, string recorded)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(documentPath)) ?? "";
        return Path.GetFullPath(Path.IsPathRooted(recorded) ? recorded : Path.Combine(directory, recorded));
    }

    private static string? Text(JsonNode? node) => node?.GetValue<string>() is { Length: > 0 } text ? text : null;
}

/// <summary>게임 파일 하나를 쓴 결과.</summary>
public enum DeliveryState
{
    /// <summary>다시 썼다.</summary>
    Written,

    /// <summary>이미 같은 내용이다 — 쓰지 않았다.</summary>
    Unchanged,

    /// <summary>막는 문제가 있어 내보내지 못했다 — 게임 파일은 옛것 그대로다.</summary>
    Blocked,

    /// <summary>게임 파일이 이 툴 밖에서 바뀌었다 — 덮지 않았다.</summary>
    Refused,
}

/// <summary>게임 파일 하나의 결과 — <paramref name="Kind"/>는 <c>motions</c> · <c>emojis</c>.</summary>
public sealed record DeliveryResult(string Kind, string Path, DeliveryState State, string Message)
{
    /// <summary>게임이 지금의 저작본과 같은 것을 읽는가.</summary>
    public bool Ok => State is DeliveryState.Written or DeliveryState.Unchanged;
}

/// <summary>
/// 저작본을 게임 파일로 낸다 — 화면의 저장과 <c>mt deliver</c>가 같은 함수를 지난다. 내는 내용은 <see cref="MotionExport"/> ·
/// <see cref="EmojiExport"/>의 것 그대로다(검증을 지나야 나간다). 바깥에서 바뀐 게임 파일은 덮지 않는다 — 마지막으로 쓴 지문과 견준다.
/// 게임 파일은 한 번에 바꿔 쓴다(<see cref="AtomicFile"/> — 플레이어가 0.5초마다 읽는다).
/// </summary>
public static class GameDelivery
{
    public const string MotionsKind = "motions";
    public const string EmojisKind = "emojis";

    /// <summary>
    /// 자리 파일에 적힌 게임 파일들을 다시 쓴다. 자리 파일이 없으면 빈 목록이다.
    /// <paramref name="force"/>면 바깥에서 바뀐 파일도 덮는다(처음 정본을 옮길 때 한 번).
    /// </summary>
    public static IReadOnlyList<DeliveryResult> Deliver(string documentPath, MotionDocument document, RigSchemaFile rig, bool force = false)
    {
        ArgumentNullException.ThrowIfNull(documentPath);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(rig);

        if (GameTargets.Load(documentPath) is not { } targets)
        {
            return [];
        }

        List<DeliveryResult> results = [];
        string? deliveredMotions = targets.DeliveredMotions;
        string? deliveredEmojis = targets.DeliveredEmojis;

        if (targets.Motions is { } motions)
        {
            string path = GameTargets.Resolve(documentPath, motions);

            if (MotionExport.TryExport(document, rig.NodeIds, out string json, out IReadOnlyList<MotionProblem> problems))
            {
                results.Add(WriteOne(MotionsKind, path, json, ref deliveredMotions, force, $"모션 {document.Motions.Count}개"));
            }
            else
            {
                results.Add(new DeliveryResult(MotionsKind, path, DeliveryState.Blocked,
                    $"모션의 문제 {problems.Count}건을 먼저 고친다 — 게임 파일은 옛것 그대로다: {string.Join(" ", problems.Take(3))}"));
            }
        }

        if (targets.Emojis is { } emojis)
        {
            string path = GameTargets.Resolve(documentPath, emojis);

            if (!EmojiRigFrame.TryRead(rig, out EmojiRigFrame frame, out string why))
            {
                results.Add(new DeliveryResult(EmojisKind, path, DeliveryState.Blocked, $"리그 덤프에서 이모지 리그를 읽지 못했다 — {why}"));
            }
            else if (EmojiExport.TryExport(document, frame, out string json, out IReadOnlyList<EmojiProblem> problems))
            {
                results.Add(WriteOne(EmojisKind, path, json, ref deliveredEmojis, force, $"이모지 {document.Emojis.Count}개"));
            }
            else
            {
                results.Add(new DeliveryResult(EmojisKind, path, DeliveryState.Blocked,
                    $"이모지의 문제 {problems.Count}건을 먼저 고친다 — 게임 파일은 옛것 그대로다: {string.Join(" ", problems.Take(3))}"));
            }
        }

        if (deliveredMotions != targets.DeliveredMotions || deliveredEmojis != targets.DeliveredEmojis)
        {
            (targets with { DeliveredMotions = deliveredMotions, DeliveredEmojis = deliveredEmojis }).Save(documentPath);
        }

        return results;
    }

    /// <summary>결과들을 상태 줄 한 줄로. 빈 목록이면 빈 글이다.</summary>
    public static string Describe(IReadOnlyList<DeliveryResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        return string.Join(" / ", results.Select(r => r.State switch
        {
            DeliveryState.Written => $"게임에 썼다: {Path.GetFileName(r.Path)} — {r.Message}",
            DeliveryState.Unchanged => $"게임 파일 그대로: {Path.GetFileName(r.Path)}",
            DeliveryState.Blocked => $"게임에 쓰지 못했다({Path.GetFileName(r.Path)}): {r.Message}",
            _ => $"게임 파일을 덮지 않았다({Path.GetFileName(r.Path)}): {r.Message}",
        }));
    }

    private static DeliveryResult WriteOne(string kind, string path, string json, ref string? delivered, bool force, string what)
    {
        string print = Fingerprint(json);
        string? missingFolder = null;

        if (File.Exists(path))
        {
            string existing = Fingerprint(File.ReadAllText(path));

            if (existing == print)
            {
                delivered = print;
                return new DeliveryResult(kind, path, DeliveryState.Unchanged, what);
            }

            if (existing != delivered && !force)
            {
                return new DeliveryResult(kind, path, DeliveryState.Refused,
                    "이 툴이 마지막으로 쓴 내용이 아니다 — 바깥에서 고쳤거나 처음 잇는 파일이다. 덮으려면 「게임 파일 자리…」에서 덮어도 된다고 다시 정한다(mt deliver <문서> --force true)");
            }
        }
        else if (Path.GetDirectoryName(path) is { Length: > 0 } directory && !Directory.Exists(directory))
        {
            // 프로젝트의 game/ 안이면 만든다 — 자리가 정해져 있다(이야기의 샷 모션은 game/story/<이야기>에 처음 쓰는 것일 수 있다).
            if (!ProjectFolder.IsInGameFolder(path))
            {
                return new DeliveryResult(kind, path, DeliveryState.Blocked, $"폴더가 없다: {directory}");
            }

            missingFolder = directory;
        }

        try
        {
            if (missingFolder is not null)
            {
                Directory.CreateDirectory(missingFolder);
            }

            // 한 번에 바꿔 쓴다 — 켜 둔 플레이어가 쓰다 만 파일을 읽지 않게.
            AtomicFile.WriteAllText(path, json);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 이 파일만 막힌 것으로 둔다 — 다른 게임 파일은 이어 쓰고, 이미 쓴 것의 지문은 자리 파일에 남는다(남지 않으면 다음 저장이 제가 쓴 파일을 "바깥에서 바뀌었다"고 본다).
            return new DeliveryResult(kind, path, DeliveryState.Blocked,
                $"바꿔 쓰지 못했다 — 게임 파일은 옛것 그대로다. 다른 프로그램이 잡고 있었을 수 있다 — 다시 저장해 본다: {exception.Message}");
        }

        delivered = print;
        return new DeliveryResult(kind, path, DeliveryState.Written, what);
    }

    /// <summary>그 파일의 지문 — 자리 파일의 <c>delivered</c>와 견준다. 줄 끝 문자는 견주지 않는다.</summary>
    public static string FingerprintOf(string path) => Fingerprint(File.ReadAllText(path));

    // 줄 끝 문자는 견주지 않는다 — git이 체크아웃하며 CRLF로 바꾼 파일도 같은 내용이다.
    private static string Fingerprint(string text)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal)))).ToLowerInvariant();
}
