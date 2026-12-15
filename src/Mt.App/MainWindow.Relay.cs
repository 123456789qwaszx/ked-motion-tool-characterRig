using Avalonia.Controls;
using Avalonia.Threading;
using Mt.App.Services;

namespace Mt.App;

public partial class MainWindow
{
    private DocumentRelay? _documentRelay;
    private string? _relayedPath;

    private void OpenOrActivate(string path)
    {
        if ((_session.DocumentPath == null || DocumentSession.Identity(_session.DocumentPath) != DocumentSession.Identity(path)) &&
            File.Exists(path) && DocumentRelay.Forward(path, new(null, null)))
        {
            _session.SetStatus("이미 열려 있는 창을 활성화했습니다.");
            return;
        }
        ConfirmUnsaved("다른 문서를 연다", () => Guard("열기", () => OpenDocument(path)));
    }

    internal void EnableDocumentRelay()
    {
        void Bind()
        {
            string? path = _session.DocumentPath;
            if (path == _relayedPath) return;
            _documentRelay?.Dispose();
            _relayedPath = path;
            _documentRelay = path == null ? null : new DocumentRelay(path, request => Dispatcher.UIThread.Post(() =>
            {
                if (_closing || path != _session.DocumentPath) return;
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                Activate();
                if (request.Motion != null) Guard("모션 선택", () =>
                {
                    SelectOnOpen(request.Motion);
                    ReceiveCue(request.Preview, request.Motion);
                });
                CheckExternalChange();
            }));
        }
        _session.StatusChanged += (_, _) => Bind();
        _session.DocumentReplaced += (_, _) => Bind();
        Activated += (_, _) => CheckExternalChange();
        Bind();
    }

    private void CheckExternalChange() => Guard("원본 확인", () =>
    {
        if (_session.ExternallyChanged)
            _session.SetStatus("원본이 외부에서 변경되었습니다. 다른 이름으로 저장하거나 원본을 다시 여세요.");
    });
}
