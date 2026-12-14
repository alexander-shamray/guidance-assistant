using WireMock.Server;
using WireMock.Settings;

namespace GuidanceAssistant.IntegrationTests;

internal static class LoopbackServer
{
    /// <summary>
    /// A stub server on a free port of 127.0.0.1. Without an address WireMock listens on every network interface,
    /// and Windows then asks whoever runs the tests to let them through the firewall.
    /// </summary>
    public static WireMockServer Start() =>
        WireMockServer.Start(new WireMockServerSettings { Urls = ["http://127.0.0.1:0"] });
}
