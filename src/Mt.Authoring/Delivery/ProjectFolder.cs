using Mt.Authoring.Model;

namespace Mt.Authoring.Delivery;

/// <summary>그 저작본에 권하는 게임 파일의 자리 — 프로젝트 안의 정해진 곳에 든 저작본에만 있다. 권하지 않는 칸은 null.</summary>
/// <param name="Project">프로젝트 폴더(<c>ked-project.json</c>이 든 곳).</param>
/// <param name="Motions">모션을 쓸 파일(절대 경로).</param>
/// <param name="Emojis">이모지를 쓸 파일(절대 경로). 이야기의 샷 저작본에는 없다 — 플레이어는 이모지를 <c>game/emojis.json</c> 하나에서만 읽는다.</param>
public sealed record SuggestedTargets(string Project, string? Motions, string? Emojis);

/// <summary>
/// <b>프로젝트 폴더</b>(ked-presentation-runtime docs/PLAN_player.md §4 · §6) — 뿌리에 <c>ked-project.json</c>이 있는 폴더. 플레이어(KedPlayer)가
/// 읽는 것은 그 안의 <c>game/</c>이다. 저작본이 프로젝트의 정해진 곳에 있으면 게임 파일의 자리를 <b>권한다</b>(<see cref="Suggest"/>) —
/// 「게임 파일 자리…」 창이 그것을 칸에 미리 채우고, 사람이 보고 「정하기」를 누른다. 프로젝트의 <c>game/</c> 안의 자리는 폴더가 없으면
/// 만들어도 된다(<see cref="IsInGameFolder"/>).
///
///   스스로 정해 쓰지는 않는다(2026-12-10 소유자 R1) — 저작본 하나가 게임 파일 하나를 통째로 쓰므로, 같은 폴더에 저작본이 둘이면 말없이 서로를
///   지운다. 누가 그 파일을 쓰는지는 사람이 한 번 보고 정하고, 정한 자리는 지금처럼 저작본 곁의 <c>.game.json</c>에 적힌다.
///   프로젝트 파일은 있는지만 본다 — 내용은 읽지 않고, 쓰지도 않는다. 짝: ked-story-tools의 <c>ProjectFolder</c> · ked-story-director의 <c>KedProject</c>.
/// </summary>
public static class ProjectFolder
{
    /// <summary>프로젝트 파일 — 이것이 있는 폴더가 프로젝트다.</summary>
    public const string FileName = "ked-project.json";

    /// <summary>어휘 몸짓 · 이모지의 저작본이 든 곳.</summary>
    public const string MotionsFolderName = "motions";

    /// <summary>이야기 폴더들이 든 곳.</summary>
    public const string StoriesFolderName = "stories";

    /// <summary>이야기 폴더 안의 샷 모션 저작본이 든 곳.</summary>
    public const string ShotsFolderName = "shots";

    /// <summary>플레이어가 읽는 곳.</summary>
    public const string GameFolderName = "game";

    /// <summary><c>game/</c> 안의 이야기 폴더들이 든 곳.</summary>
    public const string GameStoryFolderName = "story";

    /// <summary>어휘 몸짓 — <c>game/</c> 바로 아래의 하나.</summary>
    public const string MotionsFileName = "motions.json";

    /// <summary>이모지 — <c>game/</c> 바로 아래의 하나.</summary>
    public const string EmojisFileName = "emojis.json";

    /// <summary>더 읽는 모션(이야기의 샷 모션) — <c>game/</c> 아래 어디든, 이 끝이면 플레이어가 읽는다.</summary>
    public const string MoreMotionsSuffix = ".motions.json";

    /// <summary>사람이 넣는 그림이 든 곳 — 플레이어가 읽는다(런타임 docs/PLAN_player.md §5.2).</summary>
    public const string AssetsFolderName = "assets";

    /// <summary><c>assets/</c> 안의 이모지 그림 — <c>&lt;키&gt;.png</c>.</summary>
    public const string EmojiPicturesFolderName = "emojis";

    /// <summary>
    /// 그 저작본이 든 프로젝트의 이모지 그림 폴더(<c>&lt;프로젝트&gt;/assets/emojis</c>) — 프로젝트 밖이면 null(플레이어 P4 G6).
    /// 프로젝트 안의 저작본은 이모지의 그림을 문서에 적힌 경로가 아니라 여기서 읽는다(<see cref="EmojiPictureIn"/>) — 플레이어가 그리는 그림과 같다.
    /// 프로젝트 밖의 저작본은 전처럼 문서 기준 경로로 읽는다.
    /// </summary>
    public static string? EmojiPicturesOf(string documentPath)
    {
        ArgumentNullException.ThrowIfNull(documentPath);

        return Path.GetDirectoryName(Path.GetFullPath(documentPath)) is { Length: > 0 } folder && Find(folder) is { } project
            ? Path.Combine(project, AssetsFolderName, EmojiPicturesFolderName)
            : null;
    }

    /// <summary>
    /// 프로젝트의 이모지 그림 폴더에서 그 그림의 파일 — <c>&lt;폴더&gt;/&lt;키&gt;.png</c>. 키는 문서에 적힌 경로의 파일 이름이다
    /// (<see cref="EmojiRigAsset.SpriteKeyOf"/> — 내보낸 <c>emojis.json</c>에 적히는 이름과 같다).
    /// </summary>
    public static string EmojiPictureIn(string emojiPictures, string image)
    {
        ArgumentNullException.ThrowIfNull(emojiPictures);
        ArgumentNullException.ThrowIfNull(image);

        return Path.Combine(emojiPictures, EmojiRigAsset.SpriteKeyOf(image) + ".png");
    }

    /// <summary>그 폴더가 든 프로젝트 — 그 폴더에서 위로 올라가며 프로젝트 파일을 찾는다. 프로젝트 밖이면 null.</summary>
    public static string? Find(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);

        for (string? current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)); current is not null; current = Path.GetDirectoryName(current))
        {
            if (File.Exists(Path.Combine(current, FileName)))
            {
                return current;
            }
        }

        return null;
    }

    /// <summary>
    /// 그 저작본에 권하는 게임 파일의 자리(2026-12-10 소유자 R3) — 프로젝트의 <c>motions/</c>에 든 저작본은 <c>game/motions.json</c> ·
    /// <c>game/emojis.json</c>, <c>stories/&lt;이야기&gt;/shots/</c>에 든 저작본은 <c>game/story/&lt;이야기&gt;/&lt;저작본 이름&gt;.motions.json</c>(이모지는
    /// 권하지 않는다). 그 밖의 자리 · 프로젝트 밖이면 null — 권할 것이 없다.
    /// </summary>
    public static SuggestedTargets? Suggest(string documentPath)
    {
        ArgumentNullException.ThrowIfNull(documentPath);

        string document = Path.GetFullPath(documentPath);

        if (Path.GetDirectoryName(document) is not { Length: > 0 } folder || Find(folder) is not { } project)
        {
            return null;
        }

        string game = Path.Combine(project, GameFolderName);
        string[] parts = PartsOf(Path.GetRelativePath(project, folder));

        if (parts.Length == 1 && Same(parts[0], MotionsFolderName))
        {
            return new SuggestedTargets(project, Path.Combine(game, MotionsFileName), Path.Combine(game, EmojisFileName));
        }

        if (parts.Length == 3 && Same(parts[0], StoriesFolderName) && Same(parts[2], ShotsFolderName))
        {
            return new SuggestedTargets(project, Path.Combine(game, GameStoryFolderName, parts[1], StemOf(document) + MoreMotionsSuffix), null);
        }

        return null;
    }

    /// <summary>
    /// 그 파일이 어느 프로젝트의 <c>game/</c> 안에 있는가 — 그런 자리의 폴더는 없으면 만들어도 된다(2026-12-10 소유자 — 자리가 정해져 있어
    /// 엉뚱한 곳에 서지 않는다. 이야기의 샷 모션은 <c>game/story/&lt;이야기&gt;/</c>에 처음 쓰는 것일 수 있다).
    /// </summary>
    public static bool IsInGameFolder(string target)
    {
        ArgumentNullException.ThrowIfNull(target);

        string full = Path.GetFullPath(target);

        if (Path.GetDirectoryName(full) is not { Length: > 0 } folder || Find(folder) is not { } project)
        {
            return false;
        }

        string[] parts = PartsOf(Path.GetRelativePath(project, full));
        return parts.Length >= 2 && Same(parts[0], GameFolderName);
    }

    private static string[] PartsOf(string relative)
        => relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    // 저작본의 이름 — leafia01.motion-authoring.json → leafia01.
    private static string StemOf(string document)
    {
        string name = Path.GetFileName(document);
        return name.EndsWith(AuthoringFormat.AuthoringExtension, StringComparison.OrdinalIgnoreCase)
            ? name[..^AuthoringFormat.AuthoringExtension.Length]
            : Path.GetFileNameWithoutExtension(name);
    }
}
