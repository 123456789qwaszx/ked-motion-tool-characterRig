using System.Security.Cryptography;
using System.Text;
using Mt.Authoring;
using Mt.Authoring.Delivery;
using Mt.Authoring.Serialization;

namespace Mt.App.Services;

public sealed partial class DocumentSession
{
    private string? _diskVersion;
    private string? _ownRecovery;
    private string? _recoveryVersion;
    private sealed record AutoSaveOffer(string Path, string Version, long Revision);
    private AutoSaveOffer? _offered;

    internal sealed class AutoSaveChangedException() : IOException("자동 저장본이 바뀌었습니다. 최신 내용을 다시 확인하세요.");

    internal string RecoveryFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ked", "CharacterRig", "Recovery");

    internal static string Identity(string path)
    {
        var full = Path.GetFullPath(path);
        return Hash(OperatingSystem.IsWindows() ? full.ToUpperInvariant() : full);
    }

    private static string Hash(string contents) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contents)));
    private static string? VersionOf(string path) => File.Exists(path) ? Hash(File.ReadAllText(path)) : null;
    public bool ExternallyChanged => DocumentPath is { } path && VersionOf(path) != _diskVersion;

    // 같은 문서에 대한 두 앱의 검사와 교체 사이에 다른 저장이 끼어들지 않도록 한다.
    private static void Serialized(string path, Action write)
    {
        using var gate = new Mutex(false, "KedRigSave-" + Identity(path));
        try
        {
            if (!gate.WaitOne(TimeSpan.FromSeconds(3))) throw new IOException("다른 창에서 저장 중입니다. 잠시 후 다시 시도하세요.");
        }
        catch (AbandonedMutexException) { /* 이전 앱이 종료된 뒤 잠금을 넘겨받았다. */ }
        try { write(); }
        finally { gate.ReleaseMutex(); }
    }

    public static string AutoSavePathFor(string documentPath)
    {
        string full = Path.GetFullPath(documentPath);
        string stem = full.EndsWith(AuthoringFormat.AuthoringExtension, StringComparison.OrdinalIgnoreCase)
            ? full[..^AuthoringFormat.AuthoringExtension.Length] : Path.ChangeExtension(full, null);
        return stem + ".autosave" + AuthoringFormat.AuthoringExtension;
    }

    private IEnumerable<string> RecoveryFiles()
    {
        if (DocumentPath is null)
            return Directory.Exists(RecoveryFolder) ? Directory.EnumerateFiles(RecoveryFolder, "*.autosave.motion-authoring.json") : [];
        string primary = AutoSavePathFor(DocumentPath);
        string prefix = Path.GetFileName(primary) + ".";
        return Directory.EnumerateFiles(Path.GetDirectoryName(primary)!, "*.autosave.motion-authoring.json")
            .Where(p => (p == primary || Path.GetFileName(p).StartsWith(prefix, StringComparison.Ordinal))
                && File.GetLastWriteTimeUtc(p) > File.GetLastWriteTimeUtc(DocumentPath));
    }

    public string? NewerAutoSave()
    {
        _offered = null;
        string? path = RecoveryFiles().Where(p => p != _ownRecovery).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        if (path is null || VersionOf(path) is not { } version) return null;
        _offered = new AutoSaveOffer(path, version, Editor.Revision);
        return path;
    }

    // 한 번 안내한 파일과 내용에만 답을 적용한다. 경로가 같아도 다른 세션이 갱신했을 수 있다.
    private void ApplyOffer(Action<AutoSaveOffer, string> apply)
    {
        var offer = _offered ?? throw new IOException("복구할 자동 저장본이 없습니다.");
        _offered = null;
        if (Editor.InGesture || IsDirty || Editor.Revision != offer.Revision)
            throw new IOException("편집을 시작해 자동 저장본을 그대로 두었습니다.");

        Serialized(DocumentPath ?? offer.Path, () =>
        {
            if (ExternallyChanged) throw new IOException("원본이 변경되었습니다. 다시 열어 주세요.");
            if (!File.Exists(offer.Path)) throw new AutoSaveChangedException();
            string json = File.ReadAllText(offer.Path);
            if (Hash(json) != offer.Version) throw new AutoSaveChangedException();
            apply(offer, json);
        });
    }

    public void RecoverAutoSave() => ApplyOffer((offer, json) =>
    {
        LoadJson(json, DocumentPath, original: false);
        _savedStateId = -1;
        _ownRecovery = offer.Path;
        _recoveryVersion = offer.Version;
        SetStatus($"자동 저장본을 되살렸다: {Path.GetFileName(offer.Path)} — 저장해야 문서에 남는다.");
    });

    public void DiscardAutoSave() => ApplyOffer((offer, _) =>
    {
        File.Delete(offer.Path);
        SetStatus($"자동 저장본을 지웠다: {Path.GetFileName(offer.Path)}");
    });

    public string? AutoSave()
    {
        if (Editor.InGesture || !IsDirty) return null;
        if (DocumentPath == null) Directory.CreateDirectory(RecoveryFolder);
        var primary = DocumentPath != null ? AutoSavePathFor(DocumentPath)
            : Path.Combine(RecoveryFolder, $"{Guid.NewGuid():N}.autosave.motion-authoring.json");
        string json = MotionDocumentJson.Write(Editor.Document);
        Serialized(DocumentPath ?? _ownRecovery ?? primary, () =>
        {
            // 기존 복구본을 '나중에'로 둔 경우와 다른 세션의 파일을 모두 보존한다.
            string path = _ownRecovery != null && VersionOf(_ownRecovery) == _recoveryVersion
                ? _ownRecovery : File.Exists(primary) ? $"{primary}.{Guid.NewGuid():N}.autosave.motion-authoring.json" : primary;
            AtomicFile.WriteAllText(path, json);
            _ownRecovery = path;
            _recoveryVersion = Hash(json);
        });
        SetStatus($"자동 저장: {Path.GetFileName(_ownRecovery)}");
        return _ownRecovery;
    }

    public void DropOwnAutoSave() => DropOwnAutoSave(DocumentPath);

    private void DropOwnAutoSave(string? originalPath)
    {
        if (_ownRecovery is not { } path) return;
        Serialized(originalPath ?? path, () =>
        {
            if (VersionOf(path) == _recoveryVersion) File.Delete(path);
            _ownRecovery = _recoveryVersion = null;
        });
    }

    public void Save(string? path = null)
    {
        string target = path ?? DocumentPath ?? throw new InvalidOperationException("저장할 경로가 없습니다.");
        string? originalPath = DocumentPath;
        bool same = DocumentPath is { } old && Identity(old) == Identity(target);
        Serialized(target, () =>
        {
            if (same && ExternallyChanged)
                throw new IOException("원본이 외부에서 변경되거나 삭제됐습니다. 다른 이름으로 저장한 후 원본을 다시 여세요.");
            Editor.EndGesture();
            RecordSchemaIfMissing();
            var json = MotionDocumentJson.Write(Editor.Document);
            AtomicFile.WriteAllText(target, json);
            _diskVersion = Hash(json);
            DocumentPath = target;
            _offered = null;
            _savedStateId = Editor.StateId;
            UnknownKeys = Array.Empty<string>();
            ResetDelivery();
            SetStatus($"저장했다: {target}");
            DeliverToGame(target);
        });
        DropOwnAutoSave(originalPath);
    }
}
