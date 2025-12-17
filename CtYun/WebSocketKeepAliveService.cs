using System.Net.WebSockets;

namespace CtYun;

internal sealed class WebSocketKeepAliveService
{
    private static readonly byte[] InitialBinaryMessage = Convert.FromBase64String("UkVEUQIAAAACAAAAGgAAAAAAAAABAAEAAAABAAAAEgAAAAkAAAAECAAA");

    private readonly Action<string> log;
    private readonly Action<string> keepAlive;
    private readonly TimeSpan reconnectInterval;

    public WebSocketKeepAliveService(Action<string> log, Action<string> keepAlive, TimeSpan? reconnectInterval = null)
    {
        this.log = log ?? (_ => { });
        this.keepAlive = keepAlive;
        this.reconnectInterval = reconnectInterval ?? TimeSpan.FromMinutes(1);
    }

    public async Task RunAsync(ConnectSession session, CancellationToken cancellationToken)
    {
        log("日志如果显示[发送保活消息成功。]才算成功。");

        while (!cancellationToken.IsCancellationRequested)
        {
            var uri = new Uri($"wss://{session.WssHost}/clinkProxy/{session.DesktopId}/MAIN");
            using var client = new ClientWebSocket();
            client.Options.SetRequestHeader("Origin", "https://pc.ctyun.cn");
            client.Options.SetRequestHeader("Pragma", "no-cache");
            client.Options.SetRequestHeader("Cache-Control", "no-cache");
            client.Options.SetRequestHeader("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/136.0.0.0 Safari/537.36");
            client.Options.AddSubProtocol("binary");

            Task receiveTask = Task.CompletedTask;

            try
            {
                log("连接服务器中...");
                await client.ConnectAsync(uri, cancellationToken);
                log("连接成功!");

                receiveTask = ReceiveMessagesAsync(client, cancellationToken);

                log("发送连接信息.");
                await client.SendAsync(session.ConnectMessage, WebSocketMessageType.Text, true, cancellationToken);

                await Task.Delay(500, cancellationToken);
                await client.SendAsync(InitialBinaryMessage, WebSocketMessageType.Binary, true, cancellationToken);

                try
                {
                    await Task.Delay(reconnectInterval, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                }

                log("准备关闭连接重新发送保活信息.");
                if (client.State == WebSocketState.Open || client.State == WebSocketState.CloseReceived)
                {
                    await client.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
                }

                await receiveTask;
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (client.State == WebSocketState.Open || client.State == WebSocketState.CloseReceived)
                    {
                        await client.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
                    }
                }
                catch
                {
                }

                break;
            }
            catch (Exception ex)
            {
                log("WebSocket error: " + ex.Message);
                try
                {
                    await receiveTask;
                }
                catch
                {
                }
            }
        }
    }

    private async Task ReceiveMessagesAsync(ClientWebSocket ws, CancellationToken token)
    {
        var recvBuffer = new byte[4096];

        try
        {
            while (ws.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                var result = await ws.ReceiveAsync(new ArraySegment<byte>(recvBuffer), token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    log("服务器关闭..");
                    break;
                }

                var data = recvBuffer.AsSpan(0, result.Count);
                if (IsKeepAliveChallenge(data))
                {
                    var shortHex = ToHexShortString(data);
                    log("收到保活校验消息: " + shortHex);
                    keepAlive?.Invoke($"{DateTime.Now:HH:mm:ss} 收到保活校验: {shortHex}");

                    var extracted = data.ToArray();
                    var e = new Encryption();
                    var sendData = e.Execute(extracted);
                    log("发送保活消息.");
                    await ws.SendAsync(sendData, WebSocketMessageType.Binary, true, token);
                    log("发送保活消息成功。");
                    keepAlive?.Invoke($"{DateTime.Now:HH:mm:ss} 发送保活成功");
                }
                else
                {
                    var shortHex = ToHexShortString(data);
                    if (!string.IsNullOrEmpty(shortHex) && !shortHex.Contains("00000000", StringComparison.OrdinalIgnoreCase))
                    {
                        log("收到消息: " + shortHex.Replace("000000000000", ""));
                    }
                }
            }
        }
        catch
        {
        }
    }

    private static bool IsKeepAliveChallenge(ReadOnlySpan<byte> data)
    {
        return data.Length >= 5 && data[0] == 0x52 && data[1] == 0x45 && data[2] == 0x44 && data[3] == 0x51 && data[4] == 0x02;
    }

    private static string ToHexShortString(ReadOnlySpan<byte> data, int maxBytes = 64)
    {
        if (data.IsEmpty)
        {
            return string.Empty;
        }

        var len = Math.Min(data.Length, maxBytes);
        return Convert.ToHexString(data.Slice(0, len));
    }
}
