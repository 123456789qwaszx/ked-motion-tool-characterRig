namespace Mt.Authoring.Delivery;

/// <summary>
/// <b>프로젝트 폴더</b>(ked-presentation-runtime docs/PLAN_player.md §4 · §6) — 뿌리에 <c>ked-project.json</c>이 있는 폴더. 플레이어(KedPlayer)가
/// 읽는 것은 그 안의 <c>game/</c>이다. 프로젝트의 <c>game/</c> 안의 자리는 폴더가 없으면 만들어도 된다(<see cref="IsInGameFolder"/>).
///
///   프로젝트 파일은 있는지만 본다 — 내용은 읽지 않고, 쓰지도 않는다. 짝: ked-story-tools의 <c>ProjectFolder</c> · ked-story-director의 <c>KedProject</c>.
/// </summary>
public static class ProjectFolder
{
    /// <summary>프로젝트 파일 — 이것이 있는 폴더가 프로젝트다.</summary>
    public const string FileName = "ked-project.json";

    /// <summary>플레이어가 읽는 곳.</summary>
    public const string GameFolderName = "game";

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

        string[] parts = Path.GetRelativePath(project, full)
            .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && string.Equals(parts[0], GameFolderName, StringComparison.OrdinalIgnoreCase);
    }
}
