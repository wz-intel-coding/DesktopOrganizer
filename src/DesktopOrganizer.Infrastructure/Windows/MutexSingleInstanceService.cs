using System.IO.Pipes;
using System.Text;
using DesktopOrganizer.Core.Interfaces;

namespace DesktopOrganizer.Infrastructure.Windows;

/// <summary>
/// 单实例运行：命名互斥量保证唯一进程，命名管道用于第二个实例激活已运行实例。
/// </summary>
public sealed class MutexSingleInstanceService : ISingleInstanceService
{
    public const string MutexName = @"Local\DesktopOrganizer.SingleInstance";

    public const string PipeName = "DesktopOrganizer.Activation";

    private const string ActivateMessage = "activate";

    private Mutex? _mutex;
    private CancellationTokenSource? _serverCts;
    private Task? _serverTask;
    private bool _disposed;

    public event EventHandler? ActivationRequested;

    public bool TryAcquire()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var mutex = new Mutex(initiallyOwned: false, MutexName, out var createdNew);
        if (createdNew)
        {
            _mutex = mutex;
            StartPipeServer();
            return true;
        }

        mutex.Dispose();
        NotifyExistingInstance();
        return false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _serverCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 已释放则忽略
        }

        try
        {
            _serverTask?.Wait(TimeSpan.FromMilliseconds(500));
        }
        catch (Exception)
        {
            // 退出阶段忽略等待异常
        }

        _serverCts?.Dispose();
        _mutex?.Dispose();
    }

    private void StartPipeServer()
    {
        _serverCts = new CancellationTokenSource();
        var token = _serverCts.Token;
        _serverTask = Task.Run(() => RunPipeServerAsync(token), token);
    }

    private async Task RunPipeServerAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                using var reader = new StreamReader(
                    server,
                    Encoding.UTF8,
                    detectEncodingFromByteOrderMarks: false,
                    bufferSize: 256,
                    leaveOpen: true);
                var message = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (string.Equals(message?.Trim(), ActivateMessage, StringComparison.OrdinalIgnoreCase))
                {
                    ActivationRequested?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                try
                {
                    await Task.Delay(100, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private static void NotifyExistingInstance()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.None);
                client.Connect(400);
                using var writer = new StreamWriter(client, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
                {
                    AutoFlush = true
                };
                writer.WriteLine(ActivateMessage);
                return;
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }
}
