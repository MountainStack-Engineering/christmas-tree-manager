using System.Net.Sockets;

namespace ChristmasTreeManager.Services;

// Nur der TCP-Verbindungsaufbau läuft über den internen Proxy. SNI und TLS-Prüfung
// verwenden weiterhin den jeweiligen API-Host. Der Containername bleibt für alte Releases bestehen.
internal static class ApiGateway
{
    internal static SocketsHttpHandler Handler(string host, int port, bool gateway)
    {
        var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false };
        if (gateway) handler.ConnectCallback = async (context, token) =>
        {
            if (context.DnsEndPoint.Port != 443 || !string.Equals(context.DnsEndPoint.Host, host, StringComparison.OrdinalIgnoreCase))
                throw new HttpRequestException("Ziel für diese API nicht freigegeben.");
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync("microsoft", port, token);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch { socket.Dispose(); throw; }
        };
        return handler;
    }
}
