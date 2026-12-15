using System.IO.Pipes;
using System.Text.Json;

namespace Mt.App.Services;

// 저작본 경로마다 한 수신자만 둔다. 전달하는 값은 열려 있는 문서의 모션과 미리보기 조건뿐이다.
internal sealed class DocumentRelay : IDisposable
{
    internal sealed record Request(string? Motion, string? Preview);
    private readonly CancellationTokenSource _stop = new();
    private static string Name(string file) => "ked-rig-" + DocumentSession.Identity(file);

    public DocumentRelay(string file, Action<Request> receive)
    {
        _ = Listen(Name(file), receive, _stop.Token);
    }

    private static async Task Listen(string name, Action<Request> receive, CancellationToken stop)
    {
        try
        {
            using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            while (!stop.IsCancellationRequested)
            {
                await server.WaitForConnectionAsync(stop).ConfigureAwait(false);
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    timeout.CancelAfter(2000);
                    var size = new byte[4];
                    await server.ReadExactlyAsync(size, timeout.Token).ConfigureAwait(false);
                    int n = BitConverter.ToInt32(size);
                    if (n is < 1 or > 16384) continue;
                    var data = new byte[n];
                    await server.ReadExactlyAsync(data, timeout.Token).ConfigureAwait(false);
                    if (JsonSerializer.Deserialize<Request>(data) is not { } request) continue;
                    receive(request);
                    await server.WriteAsync(new byte[] { 1 }, timeout.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is System.Net.Sockets.SocketException or IOException or JsonException or OperationCanceledException) { }
                finally { server.Disconnect(); }
            }
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            // 전달할 수 없어도 저장 시 원본 변경 검사가 독립적으로 동작한다.
        }
    }

    internal static bool Forward(string file, Request request)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", Name(file), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            client.Connect(100);
            byte[] data = JsonSerializer.SerializeToUtf8Bytes(request);
            using var timeout = new CancellationTokenSource(1500);
            client.Write(BitConverter.GetBytes(data.Length));
            client.WriteAsync(data, timeout.Token).AsTask().GetAwaiter().GetResult();
            return client.ReadAsync(new byte[1], timeout.Token).AsTask().GetAwaiter().GetResult() == 1;
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or IOException or TimeoutException or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}
