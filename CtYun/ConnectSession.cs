using System.Text.Json;

namespace CtYun;

internal sealed class ConnectSession
{
    public string DesktopId { get; }
    public string WssHost { get; }
    public byte[] ConnectMessage { get; }
    public string ConnectText { get; }

    private ConnectSession(string desktopId, string wssHost, byte[] connectMessage, string connectText)
    {
        DesktopId = desktopId;
        WssHost = wssHost;
        ConnectMessage = connectMessage;
        ConnectText = connectText;
    }

    public static bool TryCreate(string connectText, out ConnectSession session, out string error)
    {
        session = null;
        error = null;

        if (string.IsNullOrWhiteSpace(connectText))
        {
            error = "connectText为空。";
            return false;
        }

        try
        {
            var connectJson = JsonSerializer.Deserialize(connectText, AppJsonSerializerContext.Default.ConnectInfo);
            if (connectJson?.data?.desktopInfo == null)
            {
                error = "connectText解析失败：desktopInfo为空。";
                return false;
            }

            var desktopInfo = connectJson.data.desktopInfo;
            var hostParts = desktopInfo.clinkLvsOutHost?.Split(":");
            if (hostParts == null || hostParts.Length != 2)
            {
                error = $"clinkLvsOutHost无效: {desktopInfo.clinkLvsOutHost}";
                return false;
            }

            var connectMessage = new ConnecMessage
            {
                type = 1,
                ssl = 1,
                host = hostParts[0],
                port = hostParts[1],
                ca = desktopInfo.caCert,
                cert = desktopInfo.clientCert,
                key = desktopInfo.clientKey,
                servername = $"{desktopInfo.host}:{desktopInfo.port}"
            };

            var connectBytes = JsonSerializer.SerializeToUtf8Bytes(connectMessage, AppJsonSerializerContext.Default.ConnecMessage);
            session = new ConnectSession(desktopInfo.desktopId.ToString(), desktopInfo.clinkLvsOutHost, connectBytes, connectText);
            return true;
        }
        catch (Exception ex)
        {
            error = $"connect数据校验错误: {ex.Message}";
            return false;
        }
    }
}
